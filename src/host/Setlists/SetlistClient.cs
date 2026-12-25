using System.Net;
using System.Text.Json;

namespace RenuevoPresenter.Host.Setlists;

/// <param name="Id">Id de la canción en Renuevo Music, sin guiones (como los ids de la biblioteca).</param>
public sealed record SetlistSong(string Id, string Title, string Lyrics);

/// <summary>La lista de una reunión armada en Renuevo Music.</summary>
/// <param name="Complete">false si algún renglón no se entendió: con esa lista no se saca nada de Servicio.</param>
public sealed record Setlist(
    string Id, DateOnly Date, string Type, string Name, IReadOnlyList<SetlistSong> Songs, bool Complete);

/// <summary>La ruta pública de Renuevo Music. No lleva código de iglesia ni otra credencial.</summary>
public sealed class SetlistClient(string siteUrl, TimeSpan? timeout = null) : IDisposable
{
    public const string DefaultSite = "https://renuevo-music.vercel.app";

    private readonly HttpClient _http = new(new SocketsHttpHandler { AllowAutoRedirect = false })
    {
        BaseAddress = new Uri(siteUrl),
        Timeout = timeout ?? TimeSpan.FromSeconds(20),
        MaxResponseContentBufferSize = 4_000_000,
    };

    /// <returns>Las listas de los próximos días, o null si no hay internet o la respuesta no sirve.</returns>
    public async Task<IReadOnlyList<Setlist>?> ListAsync(CancellationToken cancel = default)
    {
        try
        {
            using var response = await _http.GetAsync("/api/presenter/servicios", cancel);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                return null;
            }
            using var json = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancel));
            return [.. json.RootElement.GetProperty("services").EnumerateArray().Select(Parse).OfType<Setlist>()];
        }
        catch (Exception e) when (!cancel.IsCancellationRequested && e is HttpRequestException or TaskCanceledException
            or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }
    }

    // Borde de confianza: lo que no cumple el contrato se saltea, no frena a lo demás.
    private static Setlist? Parse(JsonElement item) => Valid(() =>
    {
        var rows = item.GetProperty("songs").EnumerateArray().Select(ParseSong).ToList();
        return new Setlist(
            Guid.ParseExact(item.GetProperty("id").GetString()!, "D").ToString("N"),
            DateOnly.ParseExact(item.GetProperty("date").GetString()!, "yyyy-MM-dd"),
            item.GetProperty("type").GetString()!,
            item.GetProperty("name").GetString()!.Trim(),
            [.. rows.OfType<SetlistSong>().DistinctBy(s => s.Id)],
            Complete: rows.All(s => s is not null));
    });

    private static SetlistSong? ParseSong(JsonElement item) => Valid(() =>
    {
        var song = new SetlistSong(
            Guid.ParseExact(item.GetProperty("songId").GetString()!, "D").ToString("N"),
            item.GetProperty("title").GetString()!.Trim(),
            (item.GetProperty("lyrics").GetString() ?? "").Replace("\r", "").Trim());
        return song.Title.Length is > 0 and <= 300 && song.Lyrics.Length <= 50_000 ? song : null;
    });

    private static T? Valid<T>(Func<T?> parse) where T : class
    {
        try
        {
            return parse();
        }
        catch (Exception e) when (e is FormatException or KeyNotFoundException or InvalidOperationException
            or ArgumentNullException or NullReferenceException)
        {
            return null;
        }
    }

    public void Dispose() => _http.Dispose();
}
