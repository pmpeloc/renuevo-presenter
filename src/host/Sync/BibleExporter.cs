using System.Xml;
using RenuevoPresenter.Host.Data;

namespace RenuevoPresenter.Host.Sync;

/// <summary>Reconstruye el XML Beblia desde SQLite para subirlo a Storage
/// (no dependemos de conservar el archivo original del usuario).</summary>
public static class BibleExporter
{
    public static void Export(Database db, string code, string outPath)
    {
        using var command = db.Command(
            """
            SELECT book, chapter, verse, text FROM bible_verses
            WHERE version = $version ORDER BY book, chapter, verse
            """);
        command.Parameters.AddWithValue("$version", code);
        using var reader = command.ExecuteReader();

        using var writer = XmlWriter.Create(outPath, new XmlWriterSettings { Indent = true });
        writer.WriteStartElement("bible");
        writer.WriteAttributeString("translation", code);
        var (book, chapter) = (0, 0);
        var openBook = false;
        var openChapter = false;
        var openTestament = false;
        while (reader.Read())
        {
            var (b, c) = (reader.GetInt32(0), reader.GetInt32(1));
            if (b != book)
            {
                if (openChapter)
                {
                    writer.WriteEndElement();
                    openChapter = false;
                }
                if (openBook)
                {
                    writer.WriteEndElement();
                }
                if (!openTestament || (book < 40 && b >= 40))
                {
                    if (openTestament)
                    {
                        writer.WriteEndElement();
                    }
                    writer.WriteStartElement("testament");
                    writer.WriteAttributeString("name", b >= 40 ? "New" : "Old");
                    openTestament = true;
                }
                writer.WriteStartElement("book");
                writer.WriteAttributeString("number", b.ToString());
                (book, chapter, openBook) = (b, 0, true);
            }
            if (c != chapter)
            {
                if (openChapter)
                {
                    writer.WriteEndElement();
                }
                writer.WriteStartElement("chapter");
                writer.WriteAttributeString("number", c.ToString());
                (chapter, openChapter) = (c, true);
            }
            writer.WriteStartElement("verse");
            writer.WriteAttributeString("number", reader.GetInt32(2).ToString());
            writer.WriteString(reader.GetString(3));
            writer.WriteEndElement();
        }
        if (openChapter)
        {
            writer.WriteEndElement();
        }
        if (openBook)
        {
            writer.WriteEndElement();
        }
        if (openTestament)
        {
            writer.WriteEndElement();
        }
        writer.WriteEndElement();
    }
}
