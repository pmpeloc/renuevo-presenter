namespace RenuevoPresenter.Host.Data;

/// <summary>Nombres y abreviaturas en español; los libros van solo por número (1-66).</summary>
public static class BibleBooks
{
    public sealed record BookInfo(int Number, string Name, string[] Abbreviations);

    public static readonly IReadOnlyList<BookInfo> All =
    [
        new(1, "Génesis", ["gn", "gen"]),
        new(2, "Éxodo", ["ex", "exo"]),
        new(3, "Levítico", ["lv", "lev"]),
        new(4, "Números", ["nm", "num"]),
        new(5, "Deuteronomio", ["dt", "deut"]),
        new(6, "Josué", ["jos"]),
        new(7, "Jueces", ["jue"]),
        new(8, "Rut", ["rt"]),
        new(9, "1 Samuel", ["1s", "1sa", "1sam"]),
        new(10, "2 Samuel", ["2s", "2sa", "2sam"]),
        new(11, "1 Reyes", ["1r", "1re", "1rey"]),
        new(12, "2 Reyes", ["2r", "2re", "2rey"]),
        new(13, "1 Crónicas", ["1cr", "1cro"]),
        new(14, "2 Crónicas", ["2cr", "2cro"]),
        new(15, "Esdras", ["esd"]),
        new(16, "Nehemías", ["neh"]),
        new(17, "Ester", ["est"]),
        new(18, "Job", ["job"]),
        new(19, "Salmos", ["sal", "slm", "salmo"]),
        new(20, "Proverbios", ["pr", "prov"]),
        new(21, "Eclesiastés", ["ec", "ecl"]),
        new(22, "Cantares", ["cnt", "cant"]),
        new(23, "Isaías", ["is", "isa"]),
        new(24, "Jeremías", ["jer"]),
        new(25, "Lamentaciones", ["lm", "lam"]),
        new(26, "Ezequiel", ["ez", "eze"]),
        new(27, "Daniel", ["dn", "dan"]),
        new(28, "Oseas", ["os"]),
        new(29, "Joel", ["jl"]),
        new(30, "Amós", ["am"]),
        new(31, "Abdías", ["abd"]),
        new(32, "Jonás", ["jon"]),
        new(33, "Miqueas", ["mi", "miq"]),
        new(34, "Nahúm", ["nah"]),
        new(35, "Habacuc", ["hab"]),
        new(36, "Sofonías", ["sof"]),
        new(37, "Hageo", ["hag"]),
        new(38, "Zacarías", ["zac"]),
        new(39, "Malaquías", ["mal"]),
        new(40, "Mateo", ["mt", "mat"]),
        new(41, "Marcos", ["mr", "mc", "mar"]),
        new(42, "Lucas", ["lc", "luc"]),
        new(43, "Juan", ["jn"]),
        new(44, "Hechos", ["hch", "hech"]),
        new(45, "Romanos", ["ro", "rom"]),
        new(46, "1 Corintios", ["1co", "1cor"]),
        new(47, "2 Corintios", ["2co", "2cor"]),
        new(48, "Gálatas", ["ga", "gal"]),
        new(49, "Efesios", ["ef", "efe"]),
        new(50, "Filipenses", ["fil", "flp"]),
        new(51, "Colosenses", ["col"]),
        new(52, "1 Tesalonicenses", ["1ts", "1tes"]),
        new(53, "2 Tesalonicenses", ["2ts", "2tes"]),
        new(54, "1 Timoteo", ["1ti", "1tim"]),
        new(55, "2 Timoteo", ["2ti", "2tim"]),
        new(56, "Tito", ["tit"]),
        new(57, "Filemón", ["flm", "filem"]),
        new(58, "Hebreos", ["he", "heb"]),
        new(59, "Santiago", ["stg", "sant"]),
        new(60, "1 Pedro", ["1p", "1pe", "1ped"]),
        new(61, "2 Pedro", ["2p", "2pe", "2ped"]),
        new(62, "1 Juan", ["1jn"]),
        new(63, "2 Juan", ["2jn"]),
        new(64, "3 Juan", ["3jn"]),
        new(65, "Judas", ["jud"]),
        new(66, "Apocalipsis", ["ap", "apoc"]),
    ];

    private static readonly Dictionary<string, int> Lookup = Build();

    private static Dictionary<string, int> Build()
    {
        var map = new Dictionary<string, int>();
        foreach (var book in All)
        {
            map[SongStore.Normalize(book.Name)] = book.Number;
            foreach (var abbreviation in book.Abbreviations)
            {
                map[abbreviation] = book.Number;
            }
        }
        return map;
    }

    public static string NameOf(int number) => All[number - 1].Name;

    public static int? Find(string normalizedName) =>
        Lookup.TryGetValue(normalizedName.Trim(), out var number) ? number : null;
}
