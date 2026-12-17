using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RenuevoPresenter.Host.Sync;

/// <summary>ISyncTransport real: PostgREST + Storage de Supabase.
/// El código de iglesia viaja en x-church-code y lo validan las políticas RLS.</summary>
public sealed class SupabaseTransport : ISyncTransport, IDisposable
{
    private readonly HttpClient _http;
    // los archivos (videos de decenas de MB) tardan minutos; con el timeout de la API
    // la subida se cortaba siempre y la sync quedaba en "Sin conexión"
    private readonly HttpClient _files;

    public SupabaseTransport(string baseUrl, string anonKey, Func<string?> churchCode,
        TimeSpan? apiTimeout = null)
    {
        _http = Client(baseUrl, anonKey, apiTimeout ?? TimeSpan.FromSeconds(20));
        _files = Client(baseUrl, anonKey, TimeSpan.FromMinutes(30));
        _churchCode = churchCode;
    }

    private static HttpClient Client(string baseUrl, string anonKey, TimeSpan timeout)
    {
        var http = new HttpClient { BaseAddress = new Uri(baseUrl), Timeout = timeout };
        http.DefaultRequestHeaders.Add("apikey", anonKey);
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", anonKey);
        return http;
    }

    private readonly Func<string?> _churchCode;

    public async Task<bool> IsServerMissingAsync()
    {
        try
        {
            await Dns.GetHostAddressesAsync(_http.BaseAddress!.DnsSafeHost);
            return false;
        }
        catch (SocketException ex) when (ex.SocketErrorCode == SocketError.HostNotFound)
        {
            try
            {
                // si supabase.com resuelve, la red anda: falta solo nuestro proyecto (pausado)
                await Dns.GetHostAddressesAsync("supabase.com");
                return true;
            }
            catch (SocketException)
            {
                return false;
            }
        }
        catch (SocketException)
        {
            return false;
        }
    }

    private HttpRequestMessage Request(HttpMethod method, string path, string? prefer = null)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Add("x-church-code", _churchCode() ?? "");
        if (prefer is not null)
        {
            request.Headers.Add("Prefer", prefer);
        }
        return request;
    }

    private sealed record SongRow(
        [property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("title")] string Title,
        [property: JsonPropertyName("lyrics")] string Lyrics,
        [property: JsonPropertyName("updated_at")] string UpdatedAt,
        [property: JsonPropertyName("deleted_at")] string? DeletedAt);

    private sealed record MediaRow(
        [property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("hash")] string Hash,
        [property: JsonPropertyName("kind")] string Kind,
        [property: JsonPropertyName("original_name")] string OriginalName,
        [property: JsonPropertyName("file")] string? File,
        [property: JsonPropertyName("updated_at")] string UpdatedAt,
        [property: JsonPropertyName("deleted_at")] string? DeletedAt);

    // Postgres canonicaliza los uuid con guiones; los ids locales van sin guiones.
    // Se normaliza acá, en el único borde con el remoto, para que ambos mundos coincidan.
    private static string Undash(string id) => id.Replace("-", "");

    private async Task<T> SendAsync<T>(HttpRequestMessage request)
    {
        using var response = await _http.SendAsync(request);
        response.EnsureSuccessStatusCode();
        var text = await response.Content.ReadAsStringAsync();
        return JsonSerializer.Deserialize<T>(text)!;
    }

    private static StringContent Json(object body) =>
        new(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");

    // --- canciones ---

    public async Task<IReadOnlyList<RemoteSong>> GetSongsSinceAsync(string? sinceIso)
    {
        var filter = sinceIso is null ? "" : $"&updated_at=gt.{Uri.EscapeDataString(sinceIso)}";
        var rows = await SendAsync<List<SongRow>>(Request(HttpMethod.Get,
            $"/rest/v1/songs?select=*&order=updated_at.asc&limit=1000{filter}"));
        return rows.Select(r => new RemoteSong(Undash(r.Id), r.Title, r.Lyrics, r.UpdatedAt, r.DeletedAt)).ToList();
    }

    public async Task<RemoteSong?> GetSongAsync(string id)
    {
        var rows = await SendAsync<List<SongRow>>(Request(HttpMethod.Get, $"/rest/v1/songs?id=eq.{id}&select=*"));
        return rows.Count == 0 ? null : new RemoteSong(Undash(rows[0].Id), rows[0].Title, rows[0].Lyrics, rows[0].UpdatedAt, rows[0].DeletedAt);
    }

    public async Task<string?> UpsertSongAsync(RemoteSong song, string? baseUpdatedAt)
    {
        var request = Request(HttpMethod.Patch,
            $"/rest/v1/songs?id=eq.{song.Id}&updated_at=eq.{Uri.EscapeDataString(baseUpdatedAt!)}",
            prefer: "return=representation");
        request.Content = Json(new
        {
            title = song.Title,
            lyrics = song.Lyrics,
            updated_at = song.UpdatedAt,
            deleted_at = song.DeletedAt,
        });
        var rows = await SendAsync<List<SongRow>>(request);
        return rows.Count == 0 ? null : rows[0].UpdatedAt;
    }

    public async Task<string> ForceUpsertSongAsync(RemoteSong song)
    {
        var request = Request(HttpMethod.Post, "/rest/v1/songs?on_conflict=id",
            prefer: "resolution=merge-duplicates,return=representation");
        request.Content = Json(new
        {
            id = song.Id,
            title = song.Title,
            lyrics = song.Lyrics,
            updated_at = song.UpdatedAt,
            deleted_at = song.DeletedAt,
        });
        var rows = await SendAsync<List<SongRow>>(request);
        return rows[0].UpdatedAt;
    }

    // --- medios ---

    public async Task<IReadOnlyList<RemoteMedia>> GetMediaSinceAsync(string? sinceIso)
    {
        var filter = sinceIso is null ? "" : $"&updated_at=gt.{Uri.EscapeDataString(sinceIso)}";
        var rows = await SendAsync<List<MediaRow>>(Request(HttpMethod.Get,
            $"/rest/v1/media?select=*&order=updated_at.asc&limit=1000{filter}"));
        return rows.Select(r => new RemoteMedia(Undash(r.Id), r.Hash, r.Kind, r.OriginalName, r.File, r.UpdatedAt, r.DeletedAt)).ToList();
    }

    public async Task<string> ForceUpsertMediaAsync(RemoteMedia media)
    {
        var request = Request(HttpMethod.Post, "/rest/v1/media?on_conflict=id",
            prefer: "resolution=merge-duplicates,return=representation");
        request.Content = Json(new
        {
            id = media.Id,
            hash = media.Hash,
            kind = media.Kind,
            original_name = media.OriginalName,
            file = media.File,
            updated_at = media.UpdatedAt,
        });
        var rows = await SendAsync<List<MediaRow>>(request);
        return rows[0].UpdatedAt;
    }

    // --- storage ---

    public async Task UploadFileAsync(string bucket, string path, string localFile)
    {
        var request = Request(HttpMethod.Post, $"/storage/v1/object/{bucket}/{path}");
        request.Headers.Add("x-upsert", "true");
        await using var source = File.OpenRead(localFile);
        request.Content = new StreamContent(source);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        using var response = await _files.SendAsync(request);
        response.EnsureSuccessStatusCode();
    }

    public async Task DownloadFileAsync(string bucket, string path, string localFile)
    {
        using var response = await _files.SendAsync(Request(HttpMethod.Get, $"/storage/v1/object/{bucket}/{path}"),
            HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        await using var target = File.Create(localFile);
        await response.Content.CopyToAsync(target);
    }

    public async Task<long> GetStorageBytesAsync()
    {
        long total = 0;
        foreach (var bucket in new[] { "media", "bibles" })
        {
            var offset = 0;
            while (true)
            {
                var request = Request(HttpMethod.Post, $"/storage/v1/object/list/{bucket}");
                request.Content = Json(new { prefix = "", limit = 1000, offset });
                var items = await SendAsync<List<JsonElement>>(request);
                foreach (var item in items)
                {
                    if (item.TryGetProperty("metadata", out var metadata)
                        && metadata.ValueKind == JsonValueKind.Object
                        && metadata.TryGetProperty("size", out var size))
                    {
                        total += size.GetInt64();
                    }
                }
                if (items.Count < 1000)
                {
                    break;
                }
                offset += 1000;
            }
        }
        return total;
    }

    // --- biblias ---

    public async Task<IReadOnlyList<RemoteBibleVersion>> GetBibleVersionsAsync()
    {
        var rows = await SendAsync<List<JsonElement>>(Request(HttpMethod.Get,
            "/rest/v1/bible_versions?select=code,name,storage_path"));
        return rows.Select(r => new RemoteBibleVersion(
            r.GetProperty("code").GetString()!,
            r.GetProperty("name").GetString()!,
            r.GetProperty("storage_path").GetString()!)).ToList();
    }

    public async Task UpsertBibleVersionAsync(RemoteBibleVersion version)
    {
        var request = Request(HttpMethod.Post, "/rest/v1/bible_versions?on_conflict=code",
            prefer: "resolution=merge-duplicates");
        request.Content = Json(new { code = version.Code, name = version.Name, storage_path = version.StoragePath });
        using var response = await _http.SendAsync(request);
        response.EnsureSuccessStatusCode();
    }

    // --- ajustes ---

    public async Task<string?> GetSettingAsync(string key)
    {
        var rows = await SendAsync<List<JsonElement>>(Request(HttpMethod.Get,
            $"/rest/v1/app_settings?key=eq.{key}&select=value"));
        return rows.Count == 0 ? null : rows[0].GetProperty("value").GetRawText();
    }

    public async Task SetSettingAsync(string key, string json)
    {
        var request = Request(HttpMethod.Post, "/rest/v1/app_settings?on_conflict=key",
            prefer: "resolution=merge-duplicates");
        request.Content = new StringContent(
            $"{{\"key\":{JsonSerializer.Serialize(key)},\"value\":{json},\"updated_at\":\"{DateTime.UtcNow:O}\"}}",
            Encoding.UTF8, "application/json");
        using var response = await _http.SendAsync(request);
        response.EnsureSuccessStatusCode();
    }

    public void Dispose()
    {
        _http.Dispose();
        _files.Dispose();
    }
}
