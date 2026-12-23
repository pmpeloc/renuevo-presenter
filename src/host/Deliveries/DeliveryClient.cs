using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;

namespace RenuevoPresenter.Host.Deliveries;

/// <summary>Una presentación enviada desde el panel de elrenuevo.ar.</summary>
public sealed record RemoteDelivery(
    string Id, int Version, DateOnly Date, string Title, string Kind, long Size, string Sha256, Uri Url);

public sealed record DeliveryReceipt(string Id, int Version, string Device, string Status, int? Slides, string Message);

/// <summary>El archivo que llegó no es el que se subió (cortado o dañado).</summary>
public sealed class DamagedDeliveryException(string message) : Exception(message);

/// <summary>Las dos rutas del sitio para el Presenter. El código de iglesia viaja solo al sitio,
/// nunca a la dirección firmada de la que se baja el archivo.</summary>
public sealed class DeliveryClient(string siteUrl, TimeSpan? apiTimeout = null) : IDisposable
{
    public const string DefaultSite = "https://elrenuevo.ar";
    public const long MaxBytes = 52_428_800;

    // sin redirecciones: un encabezado propio se reenvía al destino, y ahí viaja el código
    private readonly HttpClient _api = new(new SocketsHttpHandler { AllowAutoRedirect = false })
    {
        BaseAddress = new Uri(siteUrl),
        Timeout = apiTimeout ?? TimeSpan.FromSeconds(20),
    };
    private readonly HttpClient _files = new() { Timeout = TimeSpan.FromMinutes(15) };

    public async Task<IReadOnlyList<RemoteDelivery>> ListAsync(string code, CancellationToken cancel = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/presenter/entregas");
        request.Headers.TryAddWithoutValidation("x-church-code", code);
        using var response = await _api.SendAsync(request, cancel);
        if (response.StatusCode != HttpStatusCode.OK)
        {
            throw new HttpRequestException($"entregas: {(int)response.StatusCode}");
        }
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancel);
        return body.GetProperty("deliveries").EnumerateArray().Select(Parse).OfType<RemoteDelivery>().ToList();
    }

    // Borde de confianza: lo que no cumple el contrato se saltea, no frena a las demás.
    private static RemoteDelivery? Parse(JsonElement item)
    {
        try
        {
            var id = Guid.ParseExact(item.GetProperty("id").GetString()!, "D").ToString("D");
            var version = item.GetProperty("version").GetInt32();
            var date = DateOnly.ParseExact(item.GetProperty("date").GetString()!, "yyyy-MM-dd");
            var title = item.GetProperty("title").GetString()!.Trim();
            var kind = item.GetProperty("kind").GetString()!;
            var size = item.GetProperty("size").GetInt64();
            var sha256 = item.GetProperty("sha256").GetString()!.ToLowerInvariant();
            var url = new Uri(item.GetProperty("url").GetString()!, UriKind.Absolute);
            var valid = kind is "zip" or "pptx"
                && version > 0 && title.Length is > 0 and <= 300
                && size is > 0 and <= MaxBytes
                && sha256.Length == 64 && sha256.All(char.IsAsciiHexDigit)
                && (url.Scheme == Uri.UriSchemeHttps || (url.Scheme == Uri.UriSchemeHttp && url.IsLoopback));
            return valid ? new RemoteDelivery(id, version, date, title, kind, size, sha256, url) : null;
        }
        catch (Exception e) when (e is FormatException or KeyNotFoundException or InvalidOperationException
            or ArgumentNullException or NullReferenceException)
        {
            return null;
        }
    }

    /// <summary>Baja a <paramref name="path"/> y comprueba tamaño y huella. Si algo no coincide, no deja nada.</summary>
    public async Task DownloadAsync(RemoteDelivery delivery, string path, CancellationToken cancel = default)
    {
        try
        {
            using var response = await _files.GetAsync(delivery.Url, HttpCompletionOption.ResponseHeadersRead, cancel);
            response.EnsureSuccessStatusCode();
            await using (var source = await response.Content.ReadAsStreamAsync(cancel))
            await using (var target = File.Create(path))
            {
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buffer = new byte[81920];
                long total = 0;
                int read;
                while ((read = await source.ReadAsync(buffer, cancel)) > 0)
                {
                    total += read;
                    if (total > delivery.Size)
                    {
                        break; // más grande de lo declarado: no se sigue bajando
                    }
                    hash.AppendData(buffer, 0, read);
                    await target.WriteAsync(buffer.AsMemory(0, read), cancel);
                }
                if (total != delivery.Size || Convert.ToHexStringLower(hash.GetHashAndReset()) != delivery.Sha256)
                {
                    throw new DamagedDeliveryException("El archivo llegó dañado.");
                }
            }
        }
        catch
        {
            File.Delete(path);
            throw;
        }
    }

    /// <returns>true si ya no hay que volver a mandarlo (anotado, o el sitio dice que esa versión no va más).</returns>
    public async Task<bool> SendReceiptAsync(string code, DeliveryReceipt receipt, CancellationToken cancel = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/presenter/recibos")
        {
            Content = JsonContent.Create(receipt, options: JsonSerializerOptions.Web),
        };
        request.Headers.TryAddWithoutValidation("x-church-code", code);
        using var response = await _api.SendAsync(request, cancel);
        return response.StatusCode is HttpStatusCode.NoContent or HttpStatusCode.NotFound or HttpStatusCode.BadRequest;
    }

    public void Dispose()
    {
        _api.Dispose();
        _files.Dispose();
    }
}
