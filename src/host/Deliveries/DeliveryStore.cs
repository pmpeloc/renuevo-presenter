using Microsoft.Data.Sqlite;
using RenuevoPresenter.Host.Data;

namespace RenuevoPresenter.Host.Deliveries;

/// <summary>Lo que esta compu sabe de una presentación enviada desde el sitio.</summary>
/// <param name="State">"downloaded": bajada, falta abrirla. "ready": guardada en esta compu. "error": no se pudo abrir.</param>
/// <param name="RefKind">Tipo en el servicio ("html" o "pptx") de la última versión que se pudo abrir.</param>
/// <param name="PlacedVersion">Versión que ya entró al servicio (0 = ninguna): no vuelve a entrar si la sacan a mano.</param>
/// <param name="Stale">Versiones viejas por borrar del disco, "tipo:id" separadas por coma.</param>
public sealed record Delivery(
    string Id, int Version, DateOnly Date, string Kind, string Title, string State,
    string? RefKind = null, string? RefId = null, string? ServiceItemId = null, int PlacedVersion = 0,
    int? Slides = null, string Message = "", bool ReceiptSent = false, string Stale = "");

public sealed class DeliveryStore(Database db)
{
    private const string Columns =
        "id, version, date, kind, title, state, ref_kind, ref_id, service_item_id, placed_version, slides, message, receipt_sent, stale";

    public IReadOnlyList<Delivery> List()
    {
        lock (db.WriteLock)
        {
            using var command = db.Command($"SELECT {Columns} FROM deliveries ORDER BY date, rowid");
            using var reader = command.ExecuteReader();
            var list = new List<Delivery>();
            while (reader.Read())
            {
                list.Add(new Delivery(
                    reader.GetString(0), reader.GetInt32(1), DateOnly.ParseExact(reader.GetString(2), "yyyy-MM-dd"),
                    reader.GetString(3), reader.GetString(4), reader.GetString(5),
                    Text(reader, 6), Text(reader, 7), Text(reader, 8), reader.GetInt32(9),
                    reader.IsDBNull(10) ? null : reader.GetInt32(10), reader.GetString(11),
                    reader.GetInt32(12) == 1, reader.GetString(13)));
            }
            return list;
        }
    }

    public Delivery? Get(string id) => List().FirstOrDefault(d => d.Id == id);

    public void Save(Delivery d)
    {
        lock (db.WriteLock)
        {
            using var command = db.Command(
                $"""
                INSERT INTO deliveries ({Columns})
                VALUES ($id, $version, $date, $kind, $title, $state, $refKind, $refId, $item, $placed, $slides, $message, $sent, $stale)
                ON CONFLICT(id) DO UPDATE SET version = $version, date = $date, kind = $kind, title = $title, state = $state,
                    ref_kind = $refKind, ref_id = $refId, service_item_id = $item, placed_version = $placed,
                    slides = $slides, message = $message, receipt_sent = $sent, stale = $stale
                """);
            command.Parameters.AddWithValue("$id", d.Id);
            command.Parameters.AddWithValue("$version", d.Version);
            command.Parameters.AddWithValue("$date", d.Date.ToString("yyyy-MM-dd"));
            command.Parameters.AddWithValue("$kind", d.Kind);
            command.Parameters.AddWithValue("$title", d.Title);
            command.Parameters.AddWithValue("$state", d.State);
            command.Parameters.AddWithValue("$refKind", (object?)d.RefKind ?? DBNull.Value);
            command.Parameters.AddWithValue("$refId", (object?)d.RefId ?? DBNull.Value);
            command.Parameters.AddWithValue("$item", (object?)d.ServiceItemId ?? DBNull.Value);
            command.Parameters.AddWithValue("$placed", d.PlacedVersion);
            command.Parameters.AddWithValue("$slides", (object?)d.Slides ?? DBNull.Value);
            command.Parameters.AddWithValue("$message", d.Message);
            command.Parameters.AddWithValue("$sent", d.ReceiptSent ? 1 : 0);
            command.Parameters.AddWithValue("$stale", d.Stale);
            command.ExecuteNonQuery();
        }
    }

    public void Delete(string id)
    {
        lock (db.WriteLock)
        {
            using var command = db.Command("DELETE FROM deliveries WHERE id = $id");
            command.Parameters.AddWithValue("$id", id);
            command.ExecuteNonQuery();
        }
    }

    private static string? Text(SqliteDataReader reader, int column) => reader.IsDBNull(column) ? null : reader.GetString(column);
}
