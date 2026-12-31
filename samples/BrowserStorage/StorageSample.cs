// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Security.Cryptography;

namespace ReactiveDB.Browser;

/// <summary>Notes in IndexedDB. The page calls each method by its name.</summary>
[SupportedOSPlatform("browser")]
internal static partial class StorageSample
{
    /// <summary>Key of the notes.</summary>
    private const string NotesKey = "notes.dbrx";

    /// <summary>Key of the imported early checkpoint.</summary>
    private const string LegacyKey = "legacy.dbrx";

    /// <summary>Key of the image that meets the quota.</summary>
    private const string QuotaKey = "quota.dbrx";

    /// <summary>Key of the number of acknowledged visits in local storage.</summary>
    private const string VisitsKey = "reactivedb-acknowledged-visits";

    /// <summary>Key of the hash of the small quota image in local storage.</summary>
    private const string QuotaHashKey = "reactivedb-quota-image";

    /// <summary>Column with the text of a note.</summary>
    private const string TextColumn = "text";

    /// <summary>Random bytes in one text of 256 KB. One SQL statement cannot contain a megabyte.</summary>
    private const int BlockBytes = 192 * 1024;

    /// <summary>Texts in one megabyte.</summary>
    private const int BlocksPerMegabyte = 4;

    /// <summary>Real IndexedDB storage.</summary>
    private static readonly IndexedDbCheckpointStore Store = new(IndexedDbJavaScript.ReadImageAsync, IndexedDbJavaScript.WriteImageAsync);

    /// <summary>Handle of this tab.</summary>
    private static BrowserDatabase? _notes;

    /// <summary>Checks that every acknowledged visit is still stored, records this visit and checks the early checkpoint.</summary>
    /// <returns>The confirmed result.</returns>
    /// <exception cref="InvalidDataException">Stored data was lost or is wrong.</exception>
    [JSExport]
    internal static async Task<string> StartAsync()
    {
        var acknowledged = long.Parse(LocalStorageJavaScript.GetItem(VisitsKey) ?? "0", CultureInfo.InvariantCulture);
        _ = await ReloadAsync();
        var stored = await CountAsync();
        if (stored < acknowledged)
        {
            throw new InvalidDataException($"BROWSER_STORAGE_FAIL: {acknowledged} visits were saved, but only {stored} are stored.");
        }

        while (true)
        {
            var visit = await CountAsync() + 1;
            await RecordVisitAsync(visit);
            try
            {
                // Two overlapping saves of one handle are not a conflict.
                await Task.WhenAll(Notes().SaveAsync(default).AsTask(), Notes().SaveAsync(default).AsTask());
            }
            catch (BrowserCheckpointConflictException)
            {
                // Another tab saved its visit first. Count this visit on top of it.
                _ = await ReloadAsync();
                continue;
            }

            LocalStorageJavaScript.SetItem(VisitsKey, visit.ToString(CultureInfo.InvariantCulture));
            return $"BROWSER_STORAGE_PASS: visit {visit}, {stored} earlier visits kept, early checkpoint contains '{await ImportLegacyAsync()}'.";
        }
    }

    /// <summary>Opens the stored notes and discards unsaved ones.</summary>
    /// <returns>All stored notes.</returns>
    [JSExport]
    internal static async Task<string> ReloadAsync()
    {
        var reloaded = _notes is null ? await BrowserDatabase.OpenAsync(Store, NotesKey, new(), default) : await _notes.ReloadAsync(default);
        _notes?.Dispose();
        _notes = reloaded;
        await reloaded.Database.ExecuteSqlAsync("CREATE TABLE IF NOT EXISTS visits (id INTEGER PRIMARY KEY)", default);
        await reloaded.Database.ExecuteSqlAsync("CREATE TABLE IF NOT EXISTS notes (text TEXT)", default);
        return await ListAsync();
    }

    /// <summary>Adds an unsaved note and waits until a reactive query reports it.</summary>
    /// <param name="text">Text of the note.</param>
    /// <returns>All notes in the reactive result.</returns>
    [JSExport]
    internal static async Task<string> AddAsync(string text)
    {
        using var observed = new ObservationQueue(Notes().Database.ObserveQuery("SELECT text FROM notes ORDER BY text", default));
        await Notes().Database.ExecuteSqlAsync($"INSERT INTO notes VALUES ({Quote(text)})", default);
        return await observed.WaitForAsync(TextColumn, text);
    }

    /// <summary>Lists the notes of this tab with SQL.</summary>
    /// <returns>All notes.</returns>
    [JSExport]
    internal static async Task<string> ListAsync()
    {
        var texts = new List<string>();
        await foreach (var row in Notes().Database.Current.QuerySql("SELECT text FROM notes ORDER BY text", default))
        {
            texts.Add((string)row[TextColumn]!);
        }

        return string.Join(", ", texts);
    }

    /// <summary>Saves the notes of this tab unless another tab has stored newer ones.</summary>
    /// <returns>The outcome.</returns>
    [JSExport]
    internal static async Task<string> SaveAsync()
    {
        try
        {
            _ = await Notes().SaveAsync(default);
            return "saved";
        }
        catch (BrowserCheckpointConflictException error)
        {
            return $"conflict: {error.Message}";
        }
    }

    /// <summary>Saves a small image and then one that is larger than the quota.</summary>
    /// <param name="megabytes">Size of the additional text.</param>
    /// <returns>The error of the browser.</returns>
    /// <exception cref="InvalidOperationException">The browser has room for the image.</exception>
    [JSExport]
    internal static async Task<string> ExceedQuotaAsync(int megabytes)
    {
        using var database = await BrowserDatabase.OpenAsync(Store, QuotaKey, new(), default);
        await database.Database.ExecuteSqlAsync("CREATE TABLE IF NOT EXISTS blocks (text TEXT)", default);
        await SaveSmallImageAsync(database);

        // A browser can compress an image before it counts the size. Random Base64 text stays large.
        for (var block = 0; block < megabytes * BlocksPerMegabyte; block++)
        {
            await database.Database.ExecuteSqlAsync($"INSERT INTO blocks VALUES ('{Convert.ToBase64String(RandomNumberGenerator.GetBytes(BlockBytes))}')", default);
        }

        try
        {
            _ = await database.SaveAsync(default);
        }
        catch (JSException error)
        {
            return $"refused: {error.Message}";
        }

        throw new InvalidOperationException($"The browser stored {megabytes} MB. Use a larger size or a smaller quota.");
    }

    /// <summary>Checks after a quota error that the small image is unchanged and that it can be saved again.</summary>
    /// <returns>The confirmed result.</returns>
    /// <exception cref="InvalidDataException">The failed save damaged the stored image.</exception>
    [JSExport]
    internal static async Task<string> CheckQuotaImageAsync()
    {
        if (await HashQuotaImageAsync() != LocalStorageJavaScript.GetItem(QuotaHashKey))
        {
            throw new InvalidDataException("The failed save changed the stored image.");
        }

        using var database = await BrowserDatabase.OpenAsync(Store, QuotaKey, new(), default);
        await SaveSmallImageAsync(database);
        return "unchanged, and saved again";
    }

    /// <summary>Saves one short text more and remembers the hash of the image outside IndexedDB.</summary>
    /// <param name="database">Handle of the image.</param>
    /// <returns>Completion of the save.</returns>
    private static async Task SaveSmallImageAsync(BrowserDatabase database)
    {
        await database.Database.ExecuteSqlAsync("INSERT INTO blocks VALUES ('small')", default);
        _ = await database.SaveAsync(default);
        LocalStorageJavaScript.SetItem(QuotaHashKey, await HashQuotaImageAsync());
    }

    /// <summary>Hashes the stored image of the quota check.</summary>
    /// <returns>Hexadecimal SHA-256 hash.</returns>
    /// <exception cref="InvalidDataException">The image is missing.</exception>
    private static async Task<string> HashQuotaImageAsync() =>
        Convert.ToHexString(SHA256.HashData(await Store.ReadAsync(QuotaKey, default) ?? throw new InvalidDataException("The stored image is missing.")));

    /// <summary>Imports the checkpoint of an early release once, and reads it from IndexedDB.</summary>
    /// <returns>The imported value.</returns>
    private static async Task<string> ImportLegacyAsync()
    {
        var stored = await Store.ReadVersionedAsync(LegacyKey, default);
        if (stored.Image is null)
        {
            await using var resource = typeof(StorageSample).Assembly.GetManifestResourceStream(LegacyKey)!;
            await using var bytes = new MemoryStream();
            await resource.CopyToAsync(bytes);

            // This validates the image before it is stored. Another tab can import the same image first.
            _ = await Database.FromCheckpointAsync(bytes.ToArray(), new(), default);
            try
            {
                _ = await Store.WriteVersionedAsync(LegacyKey, bytes.ToArray(), stored.Revision, default);
            }
            catch (BrowserCheckpointConflictException)
            {
                // The other tab has stored it.
            }
        }

        using var imported = await BrowserDatabase.OpenAsync(Store, LegacyKey, new(), default);
        var row = await imported.Database.Current.QuerySql("SELECT name FROM items WHERE id = 1", default).SingleAsync();
        return (string)row["name"]!;
    }

    /// <summary>Adds one visit and waits until a reactive query reports it.</summary>
    /// <param name="visit">Number of the visit.</param>
    /// <returns>Completion of the observation.</returns>
    private static async Task RecordVisitAsync(long visit)
    {
        var number = visit.ToString(CultureInfo.InvariantCulture);
        using var observed = new ObservationQueue(Notes().Database.ObserveQuery("SELECT id FROM visits", default));
        await Notes().Database.ExecuteSqlAsync($"INSERT INTO visits VALUES ({number})", default);
        _ = await observed.WaitForAsync("id", number);
    }

    /// <summary>Counts the visits of this tab.</summary>
    /// <returns>Number of visits.</returns>
    private static async Task<long> CountAsync() => await Notes().Database.Current.QuerySql("SELECT id FROM visits", default).LongCountAsync();

    /// <summary>Gets the open handle.</summary>
    /// <returns>Handle of this tab.</returns>
    /// <exception cref="InvalidOperationException">The page did not call StartAsync.</exception>
    private static BrowserDatabase Notes() => _notes ?? throw new InvalidOperationException("Call StartAsync first.");

    /// <summary>Writes a SQL text literal.</summary>
    /// <param name="text">Text.</param>
    /// <returns>The literal.</returns>
    private static string Quote(string text) => $"'{text.Replace("'", "''", StringComparison.Ordinal)}'";
}
