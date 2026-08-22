using System.Xml;
using RenuevoPresenter.Host.Data;

namespace RenuevoPresenter.Host.Import;

/// <summary>Importa biblias en formato Beblia XML. Sin DTD ni entidades externas.</summary>
public static class BibleImporter
{
    public static int Import(Database db, string xmlPath, string code, string name)
    {
        using var reader = XmlReader.Create(xmlPath, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
        });

        lock (db.WriteLock)
        {
            db.Execute("BEGIN");
            try
            {
                using (var delete = db.Command("DELETE FROM bible_verses WHERE version = $code"))
                {
                    delete.Parameters.AddWithValue("$code", code);
                    delete.ExecuteNonQuery();
                }
                using (var upsert = db.Command("INSERT OR REPLACE INTO bible_versions (code, name) VALUES ($code, $name)"))
                {
                    upsert.Parameters.AddWithValue("$code", code);
                    upsert.Parameters.AddWithValue("$name", name);
                    upsert.ExecuteNonQuery();
                }

                using var insert = db.Command(
                    """
                    INSERT INTO bible_verses (version, book, chapter, verse, text, text_norm)
                    VALUES ($version, $book, $chapter, $verse, $text, $textNorm)
                    """);
                var version = insert.Parameters.AddWithValue("$version", code);
                var bookParam = insert.Parameters.AddWithValue("$book", 0);
                var chapterParam = insert.Parameters.AddWithValue("$chapter", 0);
                var verseParam = insert.Parameters.AddWithValue("$verse", 0);
                var textParam = insert.Parameters.AddWithValue("$text", "");
                var textNormParam = insert.Parameters.AddWithValue("$textNorm", "");

                var count = 0;
                var book = 0;
                var chapter = 0;
                while (reader.Read())
                {
                    if (reader.NodeType != XmlNodeType.Element)
                    {
                        continue;
                    }
                    switch (reader.Name)
                    {
                        case "book":
                            book = int.Parse(reader.GetAttribute("number") ?? "0");
                            break;
                        case "chapter":
                            chapter = int.Parse(reader.GetAttribute("number") ?? "0");
                            break;
                        case "verse":
                            var number = int.Parse(reader.GetAttribute("number") ?? "0");
                            var text = reader.ReadElementContentAsString().Trim();
                            if (book is < 1 or > 66 || chapter < 1 || number < 1 || text.Length == 0)
                            {
                                continue;
                            }
                            bookParam.Value = book;
                            chapterParam.Value = chapter;
                            verseParam.Value = number;
                            textParam.Value = text;
                            textNormParam.Value = SongStore.Normalize(text);
                            insert.ExecuteNonQuery();
                            count++;
                            break;
                    }
                }
                db.Execute("COMMIT");
                return count;
            }
            catch
            {
                db.Execute("ROLLBACK");
                throw;
            }
        }
    }
}
