using RenuevoPresenter.Host.Data;
using RenuevoPresenter.Host.Projection;
using RenuevoPresenter.Host.Pptx;

namespace RenuevoPresenter.Host.Deliveries;

/// <summary>Aviso para el operador. Sticky: queda hasta que lo cierra o hasta que la versión vieja sale del aire.</summary>
public sealed record DeliveryNotice(string Id, string Text, bool Sticky);

/// <summary>Un .zip bajado y descomprimido que la ventana del operador tiene que importar.</summary>
public sealed record PendingDeck(string Id, int Version, string Title, IReadOnlyList<string> Files);

/// <summary>
/// Trae las presentaciones enviadas desde elrenuevo.ar y las deja en el servicio el día que corresponde.
/// Nunca proyecta nada, y lo que está al aire no se toca. Una vez bajadas funciona sin internet.
/// </summary>
public sealed class DeliveryService : IDisposable
{
    private const int MaxAttempts = 3;
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(60);

    private readonly DeliveryStore _store;
    private readonly DeliveryClient _client;
    private readonly ServiceStore _service;
    private readonly ProjectionService _projection;
    private readonly Func<string?> _churchCode;
    private readonly string _workDir;
    private readonly string _decksDir;
    private readonly string _pptxDir;
    private readonly Func<string, string, Task<int>>? _exportStills;

    // un ciclo por vez; _lock protege los cambios cortos, que también llegan desde la ventana del operador
    private readonly SemaphoreSlim _cycle = new(1, 1);
    private readonly Lock _lock = new();
    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly CancellationTokenSource _stop = new();
    private readonly Dictionary<string, int> _attempts = [];
    private readonly List<DeliveryNotice> _notices = [];
    private volatile string? _oldOnAir; // la versión vieja que sigue al aire: mientras esté, el aviso sticky vale
    private readonly Dictionary<string, PendingReplacement> _replaced = [];
    private DateOnly _today = DateOnly.FromDateTime(DateTime.Now);

    public sealed record PendingReplacement(string Kind, string RefId, string Title);

    public event Action? Changed;

    public DeliveryService(
        DeliveryStore store, DeliveryClient client, ServiceStore service, ProjectionService projection,
        Func<string?> churchCode, string workDir, string decksDir, string pptxDir,
        Func<string, string, Task<int>>? exportStills)
    {
        _store = store;
        _client = client;
        _service = service;
        _projection = projection;
        _churchCode = churchCode;
        _workDir = workDir;
        _decksDir = decksDir;
        _pptxDir = pptxDir;
        _exportStills = exportStills;
        Directory.CreateDirectory(workDir);
        _projection.Changed += OnProjection;
    }

    public void Start() => _ = Task.Run(async () =>
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                await RunOnceAsync(DateOnly.FromDateTime(DateTime.Now));
                await _wake.WaitAsync(Interval, _stop.Token);
            }
            catch (OperationCanceledException)
            {
                // se está cerrando la app
            }
            catch (Exception)
            {
                // disco lleno, base ocupada…: se vuelve a probar en el próximo ciclo
                await Task.Delay(Interval, _stop.Token).ContinueWith(_ => { });
            }
        }
    });

    /// <summary>Adelanta el próximo ciclo.</summary>
    public void Poke()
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

    public async Task RunOnceAsync(DateOnly today)
    {
        await _cycle.WaitAsync(_stop.Token);
        try
        {
            lock (_lock)
            {
                _today = today;
                PlaceAll(); // lo ya bajado entra aunque no haya internet
            }
            CleanWork();
            var code = _churchCode();
            if (!string.IsNullOrEmpty(code))
            {
                await FetchAsync(code, today);
            }
            await ImportPptxAsync();
            CleanStale();
            if (!string.IsNullOrEmpty(code))
            {
                await SendReceiptsAsync(code);
            }
        }
        finally
        {
            _cycle.Release();
        }
    }

    // --- bajar y comprobar ---

    private async Task FetchAsync(string code, DateOnly today)
    {
        IReadOnlyList<RemoteDelivery> remote;
        try
        {
            remote = await _client.ListAsync(code, _stop.Token);
        }
        catch (Exception e) when (IsNetwork(e))
        {
            return; // sin internet o el sitio no responde
        }
        lock (_lock)
        {
            // La quitaron en el panel antes de que entrara al servicio: no entra. Si ya entró, la saca el operador.
            foreach (var gone in _store.List().Where(d =>
                d.Date >= today && d.PlacedVersion == 0 && remote.All(r => r.Id != d.Id)))
            {
                _store.Delete(gone.Id);
            }
            foreach (var old in _store.List().Where(d => d.Date < today.AddDays(-60) && d.Stale == ""))
            {
                _store.Delete(old.Id);
            }
        }
        foreach (var delivery in remote)
        {
            var known = _store.Get(delivery.Id);
            if (known?.Version == delivery.Version && (known.State != "downloaded" || Path.Exists(WorkPath(known))))
            {
                continue;
            }
            await DownloadAsync(delivery);
        }
    }

    private async Task DownloadAsync(RemoteDelivery delivery)
    {
        var key = $"{delivery.Id}-{delivery.Version}";
        var part = Path.Combine(_workDir, $"{key}.part");
        try
        {
            await _client.DownloadAsync(delivery, part, _stop.Token);
            var target = Path.Combine(_workDir, delivery.Kind == "zip" ? key : $"{key}.pptx");
            if (delivery.Kind == "zip")
            {
                var unpacking = Path.Combine(_workDir, $"{key}.unpack");
                try
                {
                    DeliveryPackage.Extract(part, unpacking);
                    Directory.Move(unpacking, target);
                }
                finally
                {
                    DeletePath(unpacking);
                }
            }
            else
            {
                File.Move(part, target, overwrite: true);
            }
            Save("downloaded", "");
        }
        catch (InvalidDeliveryException e)
        {
            Save("error", e.Message);
        }
        catch (DamagedDeliveryException)
        {
            if (Attempt(key))
            {
                Save("error", "El archivo llega dañado. Probá subirlo de nuevo.");
            }
        }
        catch (Exception e) when (IsNetwork(e) || e is IOException)
        {
            // se cortó: no quedó nada a medias y se vuelve a probar en el próximo ciclo
        }
        finally
        {
            DeletePath(part);
        }

        void Save(string state, string message)
        {
            lock (_lock)
            {
                var row = _store.Get(delivery.Id) ?? new Delivery(delivery.Id, 0, delivery.Date, "", "", "");
                _store.Save(row with
                {
                    Version = delivery.Version,
                    Date = delivery.Date,
                    Kind = delivery.Kind,
                    Title = delivery.Title,
                    State = state,
                    Slides = null,
                    Message = message,
                    ReceiptSent = false,
                });
            }
            Changed?.Invoke();
        }
    }

    // true cuando ya se probó lo suficiente
    private bool Attempt(string key)
    {
        _attempts[key] = _attempts.GetValueOrDefault(key) + 1;
        return _attempts[key] >= MaxAttempts;
    }

    // --- abrir ---

    /// <summary>Los .zip que tiene que importar la ventana del operador (ella saca los apuntes del HTML).</summary>
    public IReadOnlyList<PendingDeck> Pending() => _store.List()
        .Where(d => d is { Kind: "zip", State: "downloaded" } && Directory.Exists(WorkPath(d)))
        .Select(d => new PendingDeck(d.Id, d.Version, d.Title, Directory
            .EnumerateFiles(WorkPath(d), "*", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(WorkPath(d), file).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)
            .ToList()))
        .ToList();

    public bool IsPending(string id, int version) => _store.Get(id) is { State: "downloaded" } d && d.Version == version;

    /// <summary>Archivo de un .zip pendiente, o null si no existe o la ruta no es segura.</summary>
    public string? PendingFile(string id, int version, string path)
    {
        if (_store.Get(id) is not { Kind: "zip", State: "downloaded" } d || d.Version != version
            || DeliveryPackage.SafePath(path) is not { } safe)
        {
            return null;
        }
        var file = Path.Combine(WorkPath(d), safe);
        return File.Exists(file) ? file : null;
    }

    /// <summary>Quedó guardada en esta compu: entra al servicio si es para hoy.</summary>
    public void Imported(string id, int version, string refKind, string refId, int slides)
    {
        lock (_lock)
        {
            if (_store.Get(id) is not { State: "downloaded" } row || row.Version != version)
            {
                return; // mientras se abría llegó otra versión
            }
            var stale = row.RefId is { } old && old != refId ? AddStale(row.Stale, $"{row.RefKind}:{old}") : row.Stale;
            if (row.RefId is { } previous && previous != refId)
            {
                _replaced[previous] = new PendingReplacement(refKind, refId, row.Title);
            }
            _store.Save(row with
            {
                State = "ready", RefKind = refKind, RefId = refId, Slides = slides, Message = "", ReceiptSent = false, Stale = stale,
            });
            PlaceAll();
        }
        CleanStale();
        Changed?.Invoke();
        Poke(); // manda el recibo
    }

    public void Failed(string id, int version, string message)
    {
        lock (_lock)
        {
            if (_store.Get(id) is not { State: "downloaded" } row || row.Version != version)
            {
                return;
            }
            _store.Save(row with { State = "error", Slides = null, Message = message, ReceiptSent = false });
        }
        Changed?.Invoke();
        Poke();
    }

    private async Task ImportPptxAsync()
    {
        foreach (var row in _store.List().Where(d => d is { Kind: "pptx", State: "downloaded" }))
        {
            if (_exportStills is null)
            {
                Failed(row.Id, row.Version, "Falta PowerPoint en esta compu.");
                continue;
            }
            if (_projection.State.ItemKind == "pptx")
            {
                return; // PowerPoint está ocupado con la reunión: se abre cuando termine
            }
            var source = WorkPath(row);
            var copy = $"{source}.import";
            try
            {
                File.Copy(source, copy, overwrite: true);
                Directory.CreateDirectory(_pptxDir);
                var (hash, count) = await PptxLibrary.ImportAsync(_pptxDir, copy, row.Title, _exportStills);
                Imported(row.Id, row.Version, "pptx", hash, count);
            }
            catch (Exception) when (!_stop.IsCancellationRequested)
            {
                if (Attempt($"{row.Id}-{row.Version}-open"))
                {
                    Failed(row.Id, row.Version, "PowerPoint no pudo abrir el archivo.");
                }
            }
            finally
            {
                DeletePath(copy);
            }
        }
    }

    // --- servicio ---

    private void PlaceAll()
    {
        foreach (var row in _store.List().Where(d => d.State == "ready" && d.PlacedVersion != d.Version))
        {
            Place(row);
        }
    }

    private void Place(Delivery row)
    {
        var item = _service.List().FirstOrDefault(i => i.Id == row.ServiceItemId);
        if (row.Date != _today)
        {
            // la corrección la pasó a otro día: la vieja sale de la lista de hoy
            if (row.Date > _today && item is not null && !OnAir(item.Kind, item.RefId))
            {
                _service.Remove(item.Id);
                _store.Save(row with { ServiceItemId = null });
            }
            return;
        }
        var slides = row.Slides == 1 ? "1 placa" : $"{row.Slides} placas";
        if (item is null)
        {
            // si ya la habían cargado a mano, es la misma: no se repite
            item = _service.List().FirstOrDefault(i => i.RefId == row.RefId) ?? _service.Add(row.RefKind!, row.RefId, row.Title);
            Notify($"Llegó «{row.Title}» · {slides}", sticky: false);
        }
        else
        {
            var onAir = item.RefId != row.RefId && OnAir(item.Kind, item.RefId);
            _service.Replace(item.Id, row.RefKind!, row.RefId!, row.Title);
            if (onAir)
            {
                _oldOnAir = LiveId(item.Kind, item.RefId);
            }
            Notify(onAir
                ? $"Hay una versión nueva de «{row.Title}». Tocala en Servicio cuando quieras pasarla."
                : $"Llegó la versión nueva de «{row.Title}» · {slides}", sticky: onAir);
        }
        _store.Save(row with { ServiceItemId = item.Id, PlacedVersion = row.Version });
    }

    private bool OnAir(string? kind, string? refId) =>
        _projection.State.ItemId == LiveId(kind, refId);

    private static string LiveId(string? kind, string? refId) => kind == "pptx" ? $"pptx:{refId}" : $"deck:{refId}";

    // Corre dentro del candado de la proyección: acá no se espera nada, el resto va por fuera.
    private void OnProjection(ProjectionState state)
    {
        if (_oldOnAir is { } old && state.ItemId != old)
        {
            _oldOnAir = null;
            _ = Task.Run(() => Changed?.Invoke());
        }
    }

    // Las versiones viejas se borran del disco recién cuando no están al aire ni en el servicio.
    private void CleanStale()
    {
        var changed = false;
        lock (_lock)
        {
            foreach (var row in _store.List().Where(d => d.Stale != ""))
            {
                var keep = new List<string>();
                foreach (var entry in row.Stale.Split(','))
                {
                    var (kind, refId) = (entry[..entry.IndexOf(':')], entry[(entry.IndexOf(':') + 1)..]);
                    if (_store.List().Any(d => d.RefId == refId))
                    {
                        continue; // otra entrega usa el mismo contenido
                    }
                    if (OnAir(kind, refId) || _service.List().Any(i => i.RefId == refId) || !TryDelete(kind, refId))
                    {
                        keep.Add(entry);
                    }
                }
                var stale = string.Join(',', keep);
                if (stale != row.Stale)
                {
                    _store.Save(row with { Stale = stale });
                    changed = true;
                }
            }
        }
        if (changed)
        {
            Changed?.Invoke();
        }
    }

    private bool TryDelete(string kind, string refId)
    {
        try
        {
            if (kind == "pptx")
            {
                PptxLibrary.Delete(_pptxDir, refId);
            }
            else
            {
                DeletePath(Path.Combine(_decksDir, refId));
            }
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false; // todavía abierta: se borra más tarde
        }
    }

    private static string AddStale(string stale, string entry) =>
        stale == "" ? entry : stale.Split(',').Contains(entry) ? stale : $"{stale},{entry}";

    // --- avisos ---

    public IReadOnlyList<DeliveryNotice> Notices()
    {
        lock (_lock)
        {
            if (_oldOnAir is null)
            {
                _notices.RemoveAll(n => n.Sticky); // ya se pasó a otra cosa: el aviso taparía a los que siguen
            }
            return [.. _notices];
        }
    }

    /// <summary>Presentaciones reemplazadas desde que abrió la app: la vieja y cuál la reemplaza.</summary>
    public IReadOnlyDictionary<string, PendingReplacement> Replaced()
    {
        lock (_lock)
        {
            return new Dictionary<string, PendingReplacement>(_replaced);
        }
    }

    public void Dismiss(string noticeId)
    {
        lock (_lock)
        {
            _notices.RemoveAll(n => n.Id == noticeId);
        }
    }

    /// <summary>Aviso de otra parte del programa que comparte el mismo cartel.</summary>
    public void Announce(string text)
    {
        lock (_lock)
        {
            Notify(text, sticky: false);
        }
    }

    private void Notify(string text, bool sticky)
    {
        _notices.Add(new DeliveryNotice(Guid.NewGuid().ToString("N"), text, sticky));
        Changed?.Invoke();
    }

    // --- recibos ---

    private async Task SendReceiptsAsync(string code)
    {
        foreach (var row in _store.List().Where(d => !d.ReceiptSent && d.State != "downloaded"))
        {
            var ready = row.State == "ready";
            var receipt = new DeliveryReceipt(row.Id, row.Version, Cut(Environment.MachineName, 120),
                row.State, ready ? row.Slides : null, ready ? "" : Cut(row.Message, 200));
            try
            {
                if (!await _client.SendReceiptAsync(code, receipt, _stop.Token))
                {
                    continue;
                }
            }
            catch (Exception e) when (IsNetwork(e))
            {
                return;
            }
            lock (_lock)
            {
                if (_store.Get(row.Id) is { } now && now.Version == row.Version && now.State == row.State)
                {
                    _store.Save(now with { ReceiptSent = true });
                }
            }
        }
    }

    // --- archivos de trabajo ---

    private string WorkPath(Delivery d) => Path.Combine(_workDir, $"{d.Id}-{d.Version}{(d.Kind == "pptx" ? ".pptx" : "")}");

    // La carpeta es solo de este servicio: queda nada más que lo que falta abrir.
    private void CleanWork()
    {
        var needed = _store.List().Where(d => d.State == "downloaded").Select(WorkPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var path in Directory.EnumerateFileSystemEntries(_workDir).Where(p => !needed.Contains(p)).ToList())
        {
            try
            {
                DeletePath(path);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // en uso: se borra en otro ciclo
            }
        }
    }

    private static void DeletePath(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }
        else
        {
            File.Delete(path);
        }
    }

    private bool IsNetwork(Exception e) =>
        !_stop.IsCancellationRequested && e is (HttpRequestException or TaskCanceledException or HttpIOException
            or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException);

    private static string Cut(string text, int max) => text.Length <= max ? text : text[..max];

    public void Dispose()
    {
        _projection.Changed -= OnProjection;
        _stop.Cancel();
        _client.Dispose();
    }
}
