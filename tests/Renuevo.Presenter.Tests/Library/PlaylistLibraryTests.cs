using Microsoft.Data.Sqlite;
using Renuevo.Presenter.Library;
using Xunit;

namespace Renuevo.Presenter.Tests.Library;

public sealed class PlaylistLibraryTests : IDisposable
{
    private readonly string _path;
    private readonly LibraryDatabase _database;
    private readonly PlaylistLibrary _library;

    public PlaylistLibraryTests()
    {
        _path = Path.Combine(Path.GetTempPath(), $"renuevo-presenter-tests-{Guid.NewGuid():N}.db");
        _database = new LibraryDatabase(_path);
        _library = new PlaylistLibrary(_database);
    }

    public void Dispose()
    {
        _database.Dispose();
        SqliteConnection.ClearAllPools();
        File.Delete(_path);
    }

    [Fact]
    public void CreateAssignsId()
    {
        var record = _library.Create("Domingo de mañana");

        Assert.NotEqual(Guid.Empty, record.Id);
        Assert.Equal("Domingo de mañana", record.Name);
        Assert.Empty(record.Items);
    }

    [Fact]
    public void ListExcludesDeletedPlaylists()
    {
        var visible = _library.Create("Visible");
        var deleted = _library.Create("Borrada");

        using (var markDeleted = _database.Connection.CreateCommand())
        {
            markDeleted.CommandText = "UPDATE playlists SET deleted_at = $deletedAt WHERE id = $id;";
            markDeleted.Parameters.AddWithValue("$deletedAt", DateTimeOffset.UtcNow.ToString("o"));
            markDeleted.Parameters.AddWithValue("$id", deleted.Id.ToString());
            markDeleted.ExecuteNonQuery();
        }

        var results = _library.List();

        Assert.Contains(results, p => p.Id == visible.Id);
        Assert.DoesNotContain(results, p => p.Id == deleted.Id);
    }

    [Fact]
    public void AddItemAppendsAtEndWithCorrectPosition()
    {
        var playlist = _library.Create("Lista");

        var first = _library.AddItem(playlist.Id, new PlaylistItemDraft("song", Guid.NewGuid().ToString()));
        var second = _library.AddItem(playlist.Id, new PlaylistItemDraft("song", Guid.NewGuid().ToString()));

        Assert.Equal(0, first.Position);
        Assert.Equal(1, second.Position);
    }

    [Fact]
    public void FindReturnsItemsInPositionAscendingWithTypeAndRefIntact()
    {
        var playlist = _library.Create("Lista");
        var songId = Guid.NewGuid().ToString();
        var verseRef = $"{Guid.NewGuid()}/Juan/3/16";

        var songItem = _library.AddItem(playlist.Id, new PlaylistItemDraft("song", songId));
        var verseItem = _library.AddItem(playlist.Id, new PlaylistItemDraft("bible_verse", verseRef));

        var found = _library.Find(playlist.Id);

        Assert.NotNull(found);
        Assert.Equal(2, found!.Items.Count);

        Assert.Equal(songItem.Id, found.Items[0].Id);
        Assert.Equal(0, found.Items[0].Position);
        Assert.Equal("song", found.Items[0].ItemType);
        Assert.Equal(songId, found.Items[0].ItemRef);

        Assert.Equal(verseItem.Id, found.Items[1].Id);
        Assert.Equal(1, found.Items[1].Position);
        Assert.Equal("bible_verse", found.Items[1].ItemType);
        Assert.Equal(verseRef, found.Items[1].ItemRef);
    }

    [Fact]
    public void ReorderChangesOrderWithoutDuplicatingOrLosingRows()
    {
        var playlist = _library.Create("Lista");
        var first = _library.AddItem(playlist.Id, new PlaylistItemDraft("song", "a"));
        var second = _library.AddItem(playlist.Id, new PlaylistItemDraft("song", "b"));
        var third = _library.AddItem(playlist.Id, new PlaylistItemDraft("song", "c"));

        _library.Reorder(playlist.Id, [third.Id, first.Id, second.Id]);

        var found = _library.Find(playlist.Id);

        Assert.Equal(3, found!.Items.Count);
        Assert.Equal(
            new[] { third.Id, first.Id, second.Id },
            found.Items.Select(i => i.Id).ToArray());
        Assert.Equal(new[] { 0, 1, 2 }, found.Items.Select(i => i.Position).ToArray());
    }

    [Fact]
    public void RemoveItemKeepsRelativeOrderOfOthers()
    {
        var playlist = _library.Create("Lista");
        var first = _library.AddItem(playlist.Id, new PlaylistItemDraft("song", "a"));
        var second = _library.AddItem(playlist.Id, new PlaylistItemDraft("song", "b"));
        var third = _library.AddItem(playlist.Id, new PlaylistItemDraft("song", "c"));

        _library.RemoveItem(playlist.Id, second.Id);

        var found = _library.Find(playlist.Id);

        Assert.Equal(new[] { first.Id, third.Id }, found!.Items.Select(i => i.Id).ToArray());
    }

    [Fact]
    public void DeleteIsRecoverable()
    {
        var playlist = _library.Create("Lista");

        _library.Delete(playlist.Id);

        Assert.DoesNotContain(_library.List(), p => p.Id == playlist.Id);

        var found = _library.Find(playlist.Id);
        Assert.NotNull(found);
    }
}
