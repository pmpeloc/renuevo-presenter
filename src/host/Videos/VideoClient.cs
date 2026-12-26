using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using RenuevoPresenter.Host.Deliveries;

namespace RenuevoPresenter.Host.Videos;

/// <summary>Un video en loop preparado para una reunión.</summary>
/// <param name="File">Nombre del .mp4; la miniatura es el mismo nombre con .jpg.</param>
public sealed record RemoteVideo(
    string Id, string Title, string Meeting, DateOnly Date, string File, long Size, string Sha256);

/// <summary>La lista pública de Renuevo Media. No lleva código de iglesia ni otra credencial.</summary>
public sealed partial class VideoClient(string siteUrl, TimeSpan? timeout = null) : IDisposable
{
    public const string DefaultSite = "https://media.elrenuevo.ar";

    private readonly HttpClient _http = new(new SocketsHttpHandler { AllowAutoRedirect = false })
    {
        BaseAddress = new Uri(siteUrl),
        Timeout = timeout ?? TimeSpan.FromSeconds(20),
        MaxResponseContentBufferSize = 1_000_000, // la lista y las miniaturas; el video no pasa por acá
    };
    private readonly DeliveryClient _files = new(siteUrl); // misma bajada que las prédicas: comprueba tamaño y huella

    /// <returns>Los videos publicados, o null si no hay internet o la respuesta no sirve.</returns>
    public async Task<IReadOnlyList<RemoteVideo>?> ListAsync(CancellationToken cancel = default)
    {
        try
        {
            using var response = await _http.GetAsync("/presenter/videos.json", cancel);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                return null;
            }
            using var json = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancel));
            return [.. json.RootElement.GetProperty("videos").EnumerateArray().Select(Parse).OfType<RemoteVideo>()];
        }
        catch (Exception e) when (!cancel.IsCancellationRequested && e is HttpRequestException or TaskCanceledException
            or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }
    }

    // Borde de confianza: lo que no cumple el contrato se saltea, no frena a lo demás.
    private static RemoteVideo? Parse(JsonElement item)
    {
        try
        {
            var video = new RemoteVideo(
                item.GetProperty("id").GetString()!,
                item.GetProperty("title").GetString()!.Trim(),
                item.GetProperty("meeting").GetString()!.Trim(),
                DateOnly.ParseExact(item.GetProperty("date").GetString()!, "yyyy-MM-dd"),
                item.GetProperty("file").GetString()!,
                item.GetProperty("size").GetInt64(),
                item.GetProperty("sha256").GetString()!);
            var valid = video.Id.Length is > 0 and <= 100
                && video.Title.Length is > 0 and <= 100
                && video.Meeting.Length is > 0 and <= 100
                && FileName().IsMatch(video.File)
                && video.Size is > 0 and <= DeliveryClient.MaxBytes
                && Hash().IsMatch(video.Sha256);
            return valid ? video : null;
        }
        catch (Exception e) when (e is FormatException or KeyNotFoundException or InvalidOperationException
            or ArgumentNullException or NullReferenceException)
        {
            return null;
        }
    }

    /// <summary>Baja el video y su miniatura. Si algo falla no queda ningún .mp4 a medias.</summary>
    public async Task DownloadAsync(RemoteVideo video, string mediaDir, CancellationToken cancel = default)
    {
        Directory.CreateDirectory(mediaDir);
        var url = new Uri(new Uri(siteUrl), $"/presenter/{video.File}");
        var thumbnail = await _http.GetByteArrayAsync($"/presenter/{Path.ChangeExtension(video.File, ".jpg")}", cancel);
        var part = Path.Combine(mediaDir, $"{video.Sha256}.part");
        await _files.DownloadAsync(
            new RemoteDelivery(video.Id, 1, video.Date, video.Title, "video", video.Size, video.Sha256, url), part, cancel);
        await File.WriteAllBytesAsync(Path.Combine(mediaDir, $"{video.Sha256}.jpg"), thumbnail, cancel);
        File.Move(part, Path.Combine(mediaDir, $"{video.Sha256}.mp4"), overwrite: true);
    }

    [GeneratedRegex(@"^[a-z0-9][a-z0-9-]*\.mp4\z")]
    private static partial Regex FileName();

    [GeneratedRegex(@"^[0-9a-f]{64}\z")]
    private static partial Regex Hash();

    public void Dispose()
    {
        _http.Dispose();
        _files.Dispose();
    }
}
