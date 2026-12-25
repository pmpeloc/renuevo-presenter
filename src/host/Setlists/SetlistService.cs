using System.Text.Json;
using RenuevoPresenter.Host.Data;
using RenuevoPresenter.Host.Deliveries;
using RenuevoPresenter.Host.Projection;

namespace RenuevoPresenter.Host.Setlists;

/// <summary>
/// Trae las listas de canciones armadas en Renuevo Music y las deja en Servicio el día de la reunión.
/// Nunca proyecta nada, no toca lo que está al aire ni la letra de una canción que ya está en la biblioteca.
/// Lo de los próximos días queda guardado: el día de la reunión funciona sin internet.
/// </summary>
/// <param name="canCreate">false mientras la biblioteca compartida no terminó de bajar: la canción puede estar ahí.</param>
public sealed class SetlistService(
    Database db, SetlistClient client, SongStore songs, ServiceStore service, DeliveryStore deliveries,
    ProjectionService projection, Func<bool> canCreate, Action<string> notify) : IDisposable
{
    private const string KidsMeeting = "domingo_ninos"; // otra reunión, a la misma hora que la general
    private const string CacheKey = "setlists";
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(60);

    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly CancellationTokenSource _stop = new();
    private readonly HashSet<string> _missing = []; // ya avisadas: no están y no tienen letra
    private volatile bool _waiting;

    /// <summary>Una canción que ya se ubicó. ItemId null: la había cargado el operador, no se saca sola.</summary>
    private sealed record Placed(string ListId, DateOnly Date, string SongId, string RefId, string? ItemId);

    public void Start() => _ = Task.Run(async () =>
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                await RunOnceAsync(DateOnly.FromDateTime(DateTime.Now));
            }
            catch (Exception)
            {
                // base ocupada, disco lleno…: se vuelve a probar en el próximo ciclo
            }
            try
            {
                await _wake.WaitAsync(Interval, _stop.Token);
            }
            catch (OperationCanceledException)
            {
                // se está cerrando la app
            }
        }
    });

    /// <summary>La sincronización avanzó: si había canciones esperándola, no se espera al próximo ciclo.</summary>
    public void LibraryChanged()
    {
        if (_waiting && canCreate() && _wake.CurrentCount == 0)
        {
            try
            {
                _wake.Release();
            }
            catch (SemaphoreFullException)
            {
                // ya había uno pedido
            }
        }
    }

    public async Task RunOnceAsync(DateOnly today)
    {
        Place(today, Load()); // lo guardado entra aunque no haya internet
        if (await client.ListAsync(_stop.Token) is { Count: > 0 } fresh)
        {
            var merged = Merge(Load(), fresh, today);
            Save(merged);
            Place(today, merged);
        }
    }

    // --- lo guardado ---

    // Una lista que vuelve vacía, o que desaparece el mismo día, no borra lo que ya se sabía.
    private static List<Setlist> Merge(IReadOnlyList<Setlist> known, IReadOnlyList<Setlist> fresh, DateOnly today) =>
    [
        .. fresh.Select(f => f.Songs.Count == 0 && known.FirstOrDefault(k => k.Id == f.Id) is { } old
            ? f with { Songs = old.Songs, Complete = old.Complete }
            : f),
        .. known.Where(k => k.Date == today && fresh.All(f => f.Id != k.Id)),
    ];

    private List<Setlist> Load()
    {
        using var command = db.Command("SELECT value FROM sync_state WHERE key = $key");
        command.Parameters.AddWithValue("$key", CacheKey);
        return command.ExecuteScalar() is string json ? JsonSerializer.Deserialize<List<Setlist>>(json) ?? [] : [];
    }

    private void Save(List<Setlist> lists)
    {
        lock (db.WriteLock)
        {
            using var command = db.Command(
                "INSERT INTO sync_state (key, value) VALUES ($key, $value) ON CONFLICT(key) DO UPDATE SET value = $value");
            command.Parameters.AddWithValue("$key", CacheKey);
            command.Parameters.AddWithValue("$value", JsonSerializer.Serialize(lists));
            command.ExecuteNonQuery();
        }
    }

    // --- servicio ---

    private void Place(DateOnly today, IReadOnlyList<Setlist> lists)
    {
        _waiting = false;
        var todays = lists.Where(l => l.Date == today && l.Type != KidsMeeting && l.Songs.Count > 0).ToList();
        foreach (var list in todays)
        {
            TakeOut(list, todays);
            PutIn(list);
        }
    }

    // Lo que quitaron de la lista en Music sale solo si lo puso este servicio y no está al aire.
    private void TakeOut(Setlist list, List<Setlist> todays)
    {
        if (!list.Complete)
        {
            return;
        }
        var placed = ListPlaced();
        foreach (var gone in placed.Where(p => p.ListId == list.Id && p.Date == list.Date && p.ItemId is not null
            && list.Songs.All(s => s.Id != p.SongId)))
        {
            var neededByAnother = placed.Any(p => p != gone && p.Date == list.Date && p.RefId == gone.RefId
                && todays.Any(l => l.Id == p.ListId && l.Songs.Any(s => s.Id == p.SongId)));
            if (service.List().FirstOrDefault(i => i.Id == gone.ItemId) is not { } item || OnAir(gone.RefId) || neededByAnother)
            {
                continue; // si la sacó el operador, queda anotada para que no vuelva
            }
            service.Remove(item.Id);
            Forget(gone);
            notify($"«{item.Title}» ya no está en la lista de {list.Name}: salió de Servicio.");
        }
    }

    private void PutIn(Setlist list)
    {
        var all = ListPlaced();
        var refs = all.Where(p => p.ListId == list.Id && p.Date == list.Date).ToDictionary(p => p.SongId, p => p.RefId);
        var known = refs.Count > 0;
        var pending = list.Songs.Where(s => !refs.ContainsKey(s.Id)).ToList();
        if (pending.Count == 0)
        {
            return;
        }
        var found = new List<(SetlistSong Song, SongRecord Record)>();
        foreach (var song in pending)
        {
            if (Resolve(song) is { } record)
            {
                found.Add((song, record));
                refs[song.Id] = record.Id;
            }
        }
        // las que quedaron de una reunión anterior pasan a su lugar en esta
        foreach (var old in all.Where(p => p.Date < list.Date && p.ItemId is not null && !OnAir(p.RefId)
            && found.Any(f => f.Record.Id == p.RefId) && service.List().Any(i => i.Id == p.ItemId)))
        {
            service.Remove(old.ItemId!);
        }
        var added = 0;
        foreach (var (song, record) in found)
        {
            string? itemId = null;
            if (SongItem(service.List(), record.Id) is null)
            {
                itemId = service.Add("song", record.Id, record.Title, Next(list, song, refs)).Id;
                added++;
            }
            Remember(new Placed(list.Id, list.Date, song.Id, record.Id, itemId));
        }
        if (added > 0)
        {
            var count = added == 1 ? "1 canción" : $"{added} canciones";
            notify(known ? $"Lista de {list.Name}: se sumó {count}." : $"Llegó la lista de {list.Name} · {count}");
        }
    }

    private SongRecord? Resolve(SetlistSong song)
    {
        if (SongMatcher.Find(songs.All(), song) is { } found)
        {
            return found;
        }
        if (!canCreate())
        {
            _waiting = true;
            return null;
        }
        if (song.Lyrics != "")
        {
            return songs.CreateWithId(song.Id, song.Title, song.Lyrics);
        }
        if (_missing.Add(song.Id))
        {
            notify($"«{song.Title}» está en la lista pero no tiene letra cargada. Agregala a mano.");
        }
        return null;
    }

    /// <summary>El ítem de Servicio delante del cual va la canción; null = al final.</summary>
    private string? Next(Setlist list, SetlistSong song, Dictionary<string, string> refs)
    {
        var items = service.List();
        var index = list.Songs.ToList().IndexOf(song);
        ServiceItem? Item(SetlistSong s) => refs.TryGetValue(s.Id, out var refId) ? SongItem(items, refId) : null;

        if (list.Songs.Take(index).Reverse().Select(Item).FirstOrDefault(i => i is not null) is { } previous)
        {
            return items.SkipWhile(i => i.Id != previous.Id).Skip(1).FirstOrDefault()?.Id;
        }
        if (list.Songs.Skip(index + 1).Select(Item).FirstOrDefault(i => i is not null) is { } following)
        {
            return following.Id;
        }
        // por contenido y no por ítem: la prédica puede estar entrando en este mismo instante
        var sermons = deliveries.List().Where(d => d.Date == list.Date && d.RefId is not null).Select(d => d.RefId).ToHashSet();
        return items.FirstOrDefault(i => i.Kind != "song" && sermons.Contains(i.RefId))?.Id;
    }

    private static ServiceItem? SongItem(IReadOnlyList<ServiceItem> items, string refId) =>
        items.FirstOrDefault(i => i.Kind == "song" && i.RefId == refId);

    private bool OnAir(string songId) => projection.State.ItemId == songId;

    // --- lo ya ubicado ---

    private List<Placed> ListPlaced()
    {
        using var command = db.Command("SELECT list_id, date, song_id, ref_id, item_id FROM setlist_songs");
        using var reader = command.ExecuteReader();
        var placed = new List<Placed>();
        while (reader.Read())
        {
            placed.Add(new Placed(reader.GetString(0), DateOnly.ParseExact(reader.GetString(1), "yyyy-MM-dd"),
                reader.GetString(2), reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetString(4)));
        }
        return placed;
    }

    private void Remember(Placed p) => Write(
        "INSERT OR REPLACE INTO setlist_songs (list_id, date, song_id, ref_id, item_id) VALUES ($list, $date, $song, $ref, $item)", p);

    private void Forget(Placed p) => Write(
        "DELETE FROM setlist_songs WHERE list_id = $list AND date = $date AND song_id = $song", p);

    private void Write(string sql, Placed p)
    {
        lock (db.WriteLock)
        {
            using var command = db.Command(sql);
            command.Parameters.AddWithValue("$list", p.ListId);
            command.Parameters.AddWithValue("$date", p.Date.ToString("yyyy-MM-dd"));
            command.Parameters.AddWithValue("$song", p.SongId);
            command.Parameters.AddWithValue("$ref", p.RefId);
            command.Parameters.AddWithValue("$item", (object?)p.ItemId ?? DBNull.Value);
            command.ExecuteNonQuery();
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        client.Dispose();
    }
}
