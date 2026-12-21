namespace RenuevoPresenter.Host.Projection;

public sealed record SlideData(string Text, string? Reference = null, string? Image = null);

/// <summary>Snapshot del contenido puesto en vivo: ediciones posteriores no lo mutan.</summary>
// Url: solo para kind "html" (deck servido en /decks); el índice viaja como #N.
public sealed record LiveItem(string Title, string Kind, IReadOnlyList<SlideData> Slides, string? Id = null, string? Url = null);

// SizeVh: canciones; VerseSizeVh/ReferenceSizeVh: versículos y cita (null = heredan el comportamiento previo).
// Color/Bold/Italic/Underline: estilo general de las canciones; Verse*: el de los versículos.
// null = como siempre (blanco, negrita, sin cursiva ni subrayado).
public sealed record DisplaySettings(
    string Position, bool BlackBox, string FontFamily, int SizeVh, bool Uppercase = false,
    int? VerseSizeVh = null, double? ReferenceSizeVh = null,
    string? Color = null, bool? Bold = null, bool? Italic = null, bool? Underline = null,
    string? VerseColor = null, bool? VerseBold = null, bool? VerseItalic = null, bool? VerseUnderline = null,
    // BoxColor: color del bordeado (la caja detrás de la letra, BlackBox la prende); null = negro.
    // TextTransition: cómo entra la letra de canciones y versículos; MediaTransition: cómo cambian
    // fondos y diapositivas. null = sin transición (como siempre).
    // VideoLoop (null = sí) y VideoMuted (null = con sonido): el video de fondo.
    // VideoPaused (null = reproduciendo) y VideoRate (null = 1; solo 0.5, 0.75 o 1).
    string? BoxColor = null, string? TextTransition = null, string? MediaTransition = null,
    bool? VideoLoop = null, bool? VideoMuted = null,
    bool? VideoPaused = null, double? VideoRate = null)
{
    public static DisplaySettings Default => new("middle", true, "Outfit", 10);

    private static readonly string[] TextTransitions = ["fade", "slide", "zoom", "blur"];
    private static readonly double[] VideoRates = [0.5, 0.75, 1.0];
    private static readonly string[] MediaTransitions = ["fade", "slide", "zoom"];

    /// <summary>Borde de confianza (operador, remoto LAN o la nube): un color es #RRGGBB o no es
    /// nada, y una transición es una de las conocidas o ninguna.</summary>
    public DisplaySettings Sanitized() => this with
    {
        Color = Hex(Color),
        VerseColor = Hex(VerseColor),
        BoxColor = Hex(BoxColor),
        TextTransition = TextTransitions.Contains(TextTransition) ? TextTransition : null,
        MediaTransition = MediaTransitions.Contains(MediaTransition) ? MediaTransition : null,
        VideoRate = VideoRate is null ? null : VideoRates.Contains(VideoRate.Value) ? VideoRate : 1.0,
    };

    private static string? Hex(string? color) =>
        color is { Length: 7 } && color[0] == '#' && color.Skip(1).All(char.IsAsciiHexDigit) ? color : null;
}

public sealed record ProjectionState(
    string? ItemId,
    string? ItemTitle,
    string? ItemKind,
    IReadOnlyList<SlideData> Slides,
    int SlideIndex,
    int SlideCount,
    string? CurrentText,
    string? NextText,
    string? Reference,
    string? BackgroundUrl,
    string? BackgroundKind,
    bool Black,
    bool Clear,
    bool OutputsOn,
    DisplaySettings Display,
    string? ItemUrl = null)
{
    public static ProjectionState Empty(DisplaySettings display) =>
        new(null, null, null, [], -1, 0, null, null, null, null, null, false, false, true, display);
}

public sealed class ProjectionService
{
    private readonly Lock _lock = new();
    private LiveItem? _item;
    private (string Url, string? Kind)? _lastBackground;

    public event Action<ProjectionState>? Changed;

    public ProjectionState State { get; private set; } = ProjectionState.Empty(DisplaySettings.Default);

    public ProjectionService(DisplaySettings? display = null)
    {
        if (display is not null)
        {
            State = ProjectionState.Empty(display);
        }
    }

    /// <param name="refresh">El mismo ítem con contenido corregido (se editó la canción en
    /// vivo): no es una proyección nueva, así que "Limpiar" queda como estaba y la diapositiva
    /// se decide acá, con lo que hay en pantalla EN ESTE MOMENTO (<paramref name="index"/> se
    /// ignora: quien avisa de la edición lo calculó antes, y mientras tanto el operador pudo
    /// pasar de diapositiva o proyectar otra cosa).</param>
    public void SetLive(LiveItem item, int index = 0, bool refresh = false) => Mutate(state =>
    {
        if (refresh)
        {
            if (_item is null || state.ItemId != item.Id || item.Slides.Count == 0)
            {
                return state; // ya hay otra cosa en vivo (o la letra quedó vacía): no se pisa
            }
            index = MatchIndex(_item.Slides, state.SlideIndex, item.Slides);
        }
        _item = item;
        // Una presentación (pptx o deck html) ocupa toda la pantalla y TAPA el fondo, pero no
        // lo quita: al "Limpiar" la presentación vuelve a verse el fondo que estaba.
        return Resolve(item, Math.Clamp(index, 0, item.Slides.Count - 1), state) with { Clear = refresh && state.Clear };
    });

    public void GoTo(int index) => Mutate(state =>
        _item is null ? state : Resolve(_item, Math.Clamp(index, 0, _item.Slides.Count - 1), state));

    public void Next() => Mutate(state =>
        _item is null ? state : Resolve(_item, Math.Min(state.SlideIndex + 1, _item.Slides.Count - 1), state));

    public void Prev() => Mutate(state =>
        _item is null ? state : Resolve(_item, Math.Max(state.SlideIndex - 1, 0), state));

    /// <summary>
    /// Pedido del dueño (2026-12-17): elegir un fondo con una presentación en vivo la saca de
    /// encima (como "Limpiar"), así se ve el video sin tener que poner una letra o un versículo.
    /// </summary>
    public void SetBackground(string? url, string? kind) =>
        Mutate(state => state with
        {
            BackgroundUrl = url,
            BackgroundKind = kind,
            // un fondo nuevo arranca reproduciendo, aunque el anterior se hubiera dejado en pausa
            Display = url != state.BackgroundUrl ? state.Display with { VideoPaused = null } : state.Display,
            Clear = state.Clear || (url is not null && state.ItemKind is "pptx" or "html"),
        });

    /// <summary>Atajo "quitar / poner el fondo": si hay fondo lo quita; si no, vuelve a poner el
    /// último que hubo (se haya quitado a mano o lo haya quitado una presentación).</summary>
    /// <param name="stillThere">Dice si el archivo de ese fondo sigue existiendo.</param>
    public void ToggleBackground(Func<string, bool>? stillThere = null) => Mutate(state =>
        state.BackgroundUrl is not null ? state with { BackgroundUrl = null, BackgroundKind = null }
        : _lastBackground is { } last && (stillThere?.Invoke(last.Url) ?? true)
            ? state with { BackgroundUrl = last.Url, BackgroundKind = last.Kind }
        : state);

    public void SetBlack(bool on) => Mutate(state => state with { Black = on });

    /// <summary>Corta (o restablece) todas las salidas: pública y escenario.</summary>
    public void SetOutputs(bool on) => Mutate(state => state with { OutputsOn = on });

    public void SetClear(bool on) => Mutate(state => state with { Clear = on });

    public void SetDisplay(DisplaySettings display) => Mutate(state => state with { Display = display.Sanitized() });

    /// <summary>Dónde queda la proyección cuando cambia el contenido del ítem en vivo.</summary>
    private static int MatchIndex(IReadOnlyList<SlideData> before, int current, IReadOnlyList<SlideData> after)
    {
        if (current < 0 || current >= before.Count)
        {
            return 0;
        }
        // Un estribillo aparece varias veces con el mismo texto: la N-ésima aparición de
        // antes es la N-ésima de ahora (o la última que quede), nunca "la primera que haya".
        int? Same(int index)
        {
            var text = before[index].Text;
            var matches = Enumerable.Range(0, after.Count).Where(i => after[i].Text == text).ToList();
            var ordinal = Enumerable.Range(0, index + 1).Count(i => before[i].Text == text);
            return matches.Count == 0 ? null : matches[Math.Min(ordinal, matches.Count) - 1];
        }
        if (Same(current) is { } found)
        {
            return found;
        }
        // se corrigió justo la diapositiva que está en pantalla, sin agregar ni quitar otras
        if (after.Count == before.Count)
        {
            return current;
        }
        // ya no existe: la anterior que sobreviva; si no queda ninguna, el principio
        for (var i = current - 1; i >= 0; i--)
        {
            if (Same(i) is { } previous)
            {
                return previous;
            }
        }
        return 0;
    }

    private static ProjectionState Resolve(LiveItem item, int index, ProjectionState state)
    {
        var current = item.Slides[index];
        var next = index + 1 < item.Slides.Count ? item.Slides[index + 1] : null;
        return state with
        {
            ItemId = item.Id,
            ItemTitle = item.Title,
            ItemKind = item.Kind,
            ItemUrl = item.Url,
            Slides = item.Slides,
            SlideIndex = index,
            SlideCount = item.Slides.Count,
            CurrentText = current.Text,
            NextText = next?.Text,
            Reference = current.Reference,
        };
    }

    private void Mutate(Func<ProjectionState, ProjectionState> change)
    {
        ProjectionState newState;
        lock (_lock)
        {
            newState = change(State);
            if (State.BackgroundUrl is { } url && newState.BackgroundUrl is null)
            {
                _lastBackground = (url, State.BackgroundKind); // para poder volver a ponerlo
            }
            State = newState;
            // Dentro del candado: con dos cambios a la vez, los avisos salen en el mismo orden en
            // que se aplicaron. Afuera podían cruzarse y el último en llegar a las pantallas era
            // el estado viejo. Ningún suscriptor bloquea ni vuelve a entrar acá.
            Changed?.Invoke(newState);
        }
    }
}
