// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Files;
using ReactiveDB.UI.Data.Stored;

namespace ReactiveDB.UI.Tests.Data.Stored;

/// <summary>Checks lists that are kept in files.</summary>
public sealed class StoredListTests
{
    /// <summary>Location of the test entries.</summary>
    private const string Location = "/data/shop.dbrx";

    /// <summary>Name of the list on disk.</summary>
    private const string FileName = "queries.json";

    /// <summary>Stored script.</summary>
    private const string Sql = "SELECT 1";

    /// <summary>Entries return with every value.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EntriesReturn()
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "profile", FileName);
        var query = new SavedQuery("Revenue", "Reports/2026", "SELECT 'ä', $year", Location, "shop") { Parameters = [new("$year", "2026", "Number")] };
        await using (var list = new StoredList<SavedQuery>(path, StoredJson.Default.ListSavedQuery))
        {
            await list.UpdateAsync(items => [.. items, query]);
        }

        await using var again = new StoredList<SavedQuery>(path, StoredJson.Default.ListSavedQuery);
        await again.FlushAsync();
        await Assert.That(again.Items.Count).IsEqualTo(1);
        await Assert.That(again.Items[0].Path).IsEqualTo("Reports/2026/Revenue");
        await Assert.That(again.Items[0].Sql).IsEqualTo(query.Sql);
        await Assert.That(again.Items[0].Parameters[0]).IsEqualTo(query.Parameters[0]);
    }

    /// <summary>Changes of a second window are not lost.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WindowsShareTheFile()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("history.json");
        await using var first = new StoredList<HistoryEntry>(path, StoredJson.Default.ListHistoryEntry);
        await using var second = new StoredList<HistoryEntry>(path, StoredJson.Default.ListHistoryEntry);
        await second.FlushAsync();
        await first.UpdateAsync(static items => HistoryLimits.Add(items, Create(Sql)));
        await second.UpdateAsync(static items => HistoryLimits.Add(items, Create("SELECT 2")));
        await Assert.That(second.Items.Count).IsEqualTo(1 + 1);
        await Assert.That(second.Items[0].Sql).IsEqualTo("SELECT 2");
    }

    /// <summary>A damaged file is kept beside the new one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DamagedFileIsKept()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File(FileName);
        await File.WriteAllTextAsync(path, "[{\"Name\":");
        await using var list = new StoredList<SavedQuery>(path, StoredJson.Default.ListSavedQuery);
        await list.UpdateAsync(static items => [.. items, new("New", string.Empty, Sql, Location, "shop")]);
        await Assert.That(list.Items.Count).IsEqualTo(1);
        await Assert.That(await File.ReadAllTextAsync($"{path}.unreadable")).IsEqualTo("[{\"Name\":");
    }

    /// <summary>Entries of a file that another program holds for a moment are not replaced by the next change.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LockedFileKeepsItsEntries()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File(FileName);
        await using (var earlier = new StoredList<SavedQuery>(path, StoredJson.Default.ListSavedQuery))
        {
            await earlier.UpdateAsync(static items => [.. items, new("Old", string.Empty, Sql, Location, "shop")]);
        }

        StoredList<SavedQuery> list;
        await using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            list = new(path, StoredJson.Default.ListSavedQuery);
            await list.UpdateAsync(static items => [.. items, new("New", string.Empty, Sql, Location, "shop")]);
            await Assert.That(list.Items).HasSingleItem();
        }

        await using (list)
        {
            await list.UpdateAsync(static items => [.. items, new("Last", string.Empty, Sql, Location, "shop")]);
        }

        await using var again = new StoredList<SavedQuery>(path, StoredJson.Default.ListSavedQuery);
        await again.FlushAsync();
        await Assert.That(string.Join(",", Array.ConvertAll([.. again.Items], static item => item.Name))).IsEqualTo("Old,New,Last");
    }

    /// <summary>A change that fails tells its caller, and the next one works again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FailedChangeDoesNotStopTheNext()
    {
        using var directory = new TemporaryDirectory();
        await using var list = new StoredList<SavedQuery>(directory.File(FileName), StoredJson.Default.ListSavedQuery);
        await Assert.That(() => list.UpdateAsync(static _ => throw new InvalidOperationException("This name is used."))).Throws<InvalidOperationException>();
        await list.UpdateAsync(static items => [.. items, new("New", string.Empty, Sql, Location, "shop")]);
        await Assert.That(list.Items).HasSingleItem();
    }

    /// <summary>The history stays small and contains a repeated script once.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HistoryIsBounded()
    {
        const int extra = 5;
        IReadOnlyList<HistoryEntry> entries = [];
        for (var index = 0; index < HistoryLimits.Entries + extra; index++)
        {
            entries = HistoryLimits.Add(entries, Create($"SELECT {index}"));
        }

        await Assert.That(entries.Count).IsEqualTo(HistoryLimits.Entries);
        await Assert.That(entries[^1].Sql).IsEqualTo($"SELECT {extra}");
        await Assert.That(HistoryLimits.Add(entries, entries[0]).Count).IsEqualTo(HistoryLimits.Entries);
        await Assert.That(HistoryLimits.Add(entries, Create(new('x', HistoryLimits.Length + 1)))).IsSameReferenceAs(entries);

        IReadOnlyList<HistoryEntry> large = [];
        for (var index = 0; index < HistoryLimits.Entries; index++)
        {
            large = HistoryLimits.Add(large, Create($"{index}{new string('x', HistoryLimits.Length - extra)}"));
        }

        await Assert.That(large.Count).IsEqualTo(HistoryLimits.Total / HistoryLimits.Length);
    }

    /// <summary>A SQL file keeps its encoding, and changes of other programs are noticed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FileKeepsItsEncoding()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("a.sql");
        await File.WriteAllTextAsync(path, "SELECT 'ü'", System.Text.Encoding.Unicode);
        var (file, text) = await SqlFile.ReadAsync(path, CancellationToken.None);
        await Assert.That(text).IsEqualTo("SELECT 'ü'");
        var written = await file.WriteAsync("SELECT 'é'", CancellationToken.None);
        await Assert.That(await File.ReadAllBytesAsync(path)).IsEquivalentTo((byte[])[.. System.Text.Encoding.Unicode.GetPreamble(), .. System.Text.Encoding.Unicode.GetBytes("SELECT 'é'")]);
        await Assert.That(written.IsChangedOutside()).IsFalse();
        File.SetLastWriteTimeUtc(path, written.Written.AddMinutes(1));
        await Assert.That(written.IsChangedOutside()).IsTrue();
    }

    /// <summary>A file of an older Windows program keeps its letters and its encoding.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OlderEncodingIsKept()
    {
        const string first = "SELECT 'Größe 5 €'";
        const string second = "SELECT 'Größe 6 €'";
        const string other = "SELECT '日本'";
        var windows = TextHead.Decoder(TextEncoding.Windows);
        using var directory = new TemporaryDirectory();
        var path = directory.File("old.sql");
        await File.WriteAllBytesAsync(path, windows.GetBytes(first));
        var (file, text) = await SqlFile.ReadAsync(path, CancellationToken.None);
        await Assert.That(text).IsEqualTo(first);
        _ = await file.WriteAsync(second, CancellationToken.None);
        await Assert.That(await File.ReadAllBytesAsync(path)).IsEquivalentTo(windows.GetBytes(second));

        // Letters that the old encoding cannot store change the file to UTF-8.
        _ = await file.WriteAsync(other, CancellationToken.None);
        await Assert.That(await File.ReadAllTextAsync(path)).IsEqualTo(other);
    }

    /// <summary>A file that lacks needed values is kept beside the new one, and nothing incomplete reaches the interface.</summary>
    /// <param name="json">Content of the file.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("[{\"Name\":null,\"Folder\":\"\",\"Sql\":\"SELECT 1\",\"Location\":\"\",\"Source\":\"\"}]")]
    [Arguments("[{\"Name\":\"a\"}]")]
    [Arguments("[{\"Name\":\"a\",\"Folder\":\"\",\"Sql\":\"SELECT 1\",\"Location\":\"\",\"Source\":\"\",\"Parameters\":null}]")]
    [Arguments("{}")]
    public async Task IncompleteEntriesAreRefused(string json)
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File(FileName);
        await File.WriteAllTextAsync(path, json);
        await using var list = new StoredList<SavedQuery>(path, StoredJson.Default.ListSavedQuery);
        await list.FlushAsync();
        await Assert.That(list.Items).IsEmpty();
        await Assert.That(await File.ReadAllTextAsync($"{path}.unreadable")).IsEqualTo(json);
    }

    /// <summary>A profile that cannot be changed does not stop the list.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProfileThatCannotBeChangedIsAccepted()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File(FileName);
        await File.WriteAllTextAsync(path, "[");

        // The damaged file cannot be put aside, because a directory has its new name.
        _ = Directory.CreateDirectory(Path.Combine($"{path}.unreadable", "full"));
        await using var list = new StoredList<SavedQuery>(path, StoredJson.Default.ListSavedQuery);
        await list.UpdateAsync(static items => [.. items, new("New", string.Empty, Sql, Location, "shop")]);
        await Assert.That(list.Items.Count).IsEqualTo(1);
    }

    /// <summary>Creates an entry.</summary>
    /// <param name="sql">Script.</param>
    /// <returns>The entry.</returns>
    private static HistoryEntry Create(string sql) => new(Location, "shop", sql, DateTimeOffset.UnixEpoch, TimeSpan.FromSeconds(1), 1, null);
}
