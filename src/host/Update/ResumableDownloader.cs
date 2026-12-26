using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Velopack.Sources;

namespace RenuevoPresenter.Host.Update;

/// <summary>
/// Baja las actualizaciones guardando lo que va llegando: si se cierra la app o se corta internet, la
/// próxima vez sigue desde donde quedó en vez de empezar de cero (pedido del dueño, 2026-12-26: una compu
/// atrasada baja ~145 MB y nunca llegaba al final). Velopack comprueba la huella del archivo terminado.
/// </summary>
public class ResumableDownloader(string partsDir, TimeSpan? retryDelay = null) : HttpClientFileDownloader
{
    private const int MaxTriesWithoutProgress = 4;
    private static readonly TimeSpan Silence = TimeSpan.FromSeconds(60); // sin recibir nada: se da por cortada

    public override async Task DownloadFile(string url, string targetFile, Action<int> progress,
        IDictionary<string, string>? headers = null, double timeout = 30, CancellationToken cancelToken = default)
    {
        Directory.CreateDirectory(partsDir);
        var part = Path.Combine(partsDir, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url)))[..16] + ".parte");
        foreach (var old in new DirectoryInfo(partsDir).GetFiles("*.parte"))
        {
            if (old.FullName != Path.GetFullPath(part) && old.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-7))
            {
                old.Delete(); // de una versión que ya no se va a bajar
            }
        }

        using var client = CreateHttpClient(headers ?? new Dictionary<string, string>(), timeout);
        for (var tries = 1; ; tries++)
        {
            var before = Length(part);
            try
            {
                await ContinueAsync(client, url, part, progress, cancelToken);
                break;
            }
            catch (Exception ex) when (!cancelToken.IsCancellationRequested && IsConnection(ex))
            {
                if (Length(part) > before)
                {
                    tries = 0; // avanzó algo: vale la pena seguir insistiendo
                }
                if (tries >= MaxTriesWithoutProgress)
                {
                    throw;
                }
                await Task.Delay(retryDelay ?? TimeSpan.FromSeconds(5), cancelToken);
            }
        }
        File.Move(part, targetFile, overwrite: true);
        progress(100);
    }

    private static async Task ContinueAsync(HttpClient client, string url, string part, Action<int> progress, CancellationToken cancelToken)
    {
        var have = Length(part);
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (have > 0)
        {
            request.Headers.Range = new RangeHeaderValue(have, null);
        }
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancelToken);
        if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
        {
            if (response.Content.Headers.ContentRange?.Length == have)
            {
                return; // ya estaba entero: se había cerrado justo al terminar
            }
            File.Delete(part);
            throw new HttpRequestException("la parte guardada no coincide");
        }
        response.EnsureSuccessStatusCode();
        var resumed = response.StatusCode == HttpStatusCode.PartialContent && response.Content.Headers.ContentRange?.From == have;
        if (response.StatusCode == HttpStatusCode.PartialContent && !resumed)
        {
            File.Delete(part);
            throw new HttpRequestException("el servidor mandó otra parte");
        }
        var done = resumed ? have : 0;
        var total = done + (response.Content.Headers.ContentLength ?? 0);

        await using var source = await response.Content.ReadAsStreamAsync(cancelToken);
        await using var target = new FileStream(part, resumed ? FileMode.Append : FileMode.Create, FileAccess.Write);
        var buffer = new byte[81920];
        var shown = -1;
        while (true)
        {
            using var quiet = CancellationTokenSource.CreateLinkedTokenSource(cancelToken);
            quiet.CancelAfter(Silence);
            var read = await source.ReadAsync(buffer, quiet.Token);
            if (read == 0)
            {
                break;
            }
            await target.WriteAsync(buffer.AsMemory(0, read), cancelToken);
            done += read;
            var percent = total > 0 ? (int)Math.Min(99, 100 * done / total) : 0;
            if (percent != shown)
            {
                progress(shown = percent);
            }
        }
        if (response.Content.Headers.ContentLength is not null && done < total)
        {
            throw new HttpRequestException("se cortó la descarga");
        }
    }

    private static long Length(string path) => File.Exists(path) ? new FileInfo(path).Length : 0;

    // un 404 o 403 no se arregla insistiendo; un corte o un servidor ocupado, sí
    private static bool IsConnection(Exception ex) => ex switch
    {
        HttpRequestException { StatusCode: { } status } => (int)status >= 500 || status == HttpStatusCode.TooManyRequests,
        HttpRequestException or HttpIOException or OperationCanceledException => true,
        IOException { InnerException: System.Net.Sockets.SocketException } => true,
        _ => false,
    };
}
