// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Microsoft.Playwright;

namespace ReactiveDB.Browser.EndToEndTests;

/// <summary>Runs the storage sample with real IndexedDB in three browser engines.</summary>
/// <param name="sample">Published sample.</param>
/// <param name="browsers">Installed browsers.</param>
[ParallelLimiter<BrowserLimit>]
[ClassDataSource<PublishedSample, Browsers>(Shared = [SharedType.PerTestSession, SharedType.PerTestSession])]
public sealed class BrowserStorageTests(PublishedSample sample, Browsers browsers)
{
    /// <summary>Method that adds a note.</summary>
    private const string Add = "AddAsync";

    /// <summary>Method that lists the notes with SQL.</summary>
    private const string List = "ListAsync";

    /// <summary>Method that opens the stored notes.</summary>
    private const string Reload = "ReloadAsync";

    /// <summary>Method that saves the notes.</summary>
    private const string Save = "SaveAsync";

    /// <summary>Outcome of a successful save.</summary>
    private const string Saved = "saved";

    /// <summary>Start of the outcome of a refused save.</summary>
    private const string Conflict = "conflict: Another tab or handle has stored newer data for 'notes.dbrx'.";

    /// <summary>Note that is saved before a reload.</summary>
    private const string KeptNote = "it's kept";

    /// <summary>Number of the visit after one reload or in a second tab.</summary>
    private const int SecondVisit = 2;

    /// <summary>Number of the visit after two reloads or tabs.</summary>
    private const int ThirdVisit = 3;

    /// <summary>Text that is larger than the free storage of the quota test.</summary>
    private const int TextMegabytes = 8;

    /// <summary>Storage that the quota test permits in Chromium.</summary>
    private const int ChromiumQuotaBytes = 2 * 1024 * 1024;

    /// <summary>Saved notes, SQL and reactive queries survive a reload of the page and a restart of the browser.</summary>
    /// <param name="engine">Browser engine.</param>
    /// <param name="cancellationToken">Test deadline.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Browsers.Chromium)]
    [Arguments(Browsers.Firefox)]
    [Arguments(Browsers.WebKit)]
    [Timeout(Browsers.TimeoutMilliseconds)]
    public async Task DataSurvivesReloadAndRestart(string engine, CancellationToken cancellationToken)
    {
        await using var site = await SecureSite.StartAsync(sample);
        using var profile = new Profile();
        await using (var context = await browsers.StartAsync(engine, profile.Path))
        {
            var (tab, status) = await SampleTab.OpenAsync(context, site.Address);
            await Assert.That(status).IsEqualTo(Passed(1));
            await Assert.That(await tab.StorageAsync(Add, KeptNote)).IsEqualTo(KeptNote);
            await Assert.That(await tab.StorageAsync(Save)).IsEqualTo(Saved);
            await Assert.That(await tab.StorageAsync(Add, "never saved")).IsEqualTo($"{KeptNote}, never saved");
            await Assert.That(await tab.ReloadPageAsync()).IsEqualTo(Passed(SecondVisit));
            await Assert.That(await tab.StorageAsync(List)).IsEqualTo(KeptNote);
        }

        cancellationToken.ThrowIfCancellationRequested();
        await using var restarted = await browsers.StartAsync(engine, profile.Path);
        var (reopened, kept) = await SampleTab.OpenAsync(restarted, site.Address);
        await Assert.That(kept).IsEqualTo(Passed(ThirdVisit));
        await Assert.That(await reopened.StorageAsync(List)).IsEqualTo(KeptNote);
    }

    /// <summary>The sample reports data that is missing after a reload.</summary>
    /// <param name="engine">Browser engine.</param>
    /// <param name="cancellationToken">Test deadline.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Browsers.Chromium)]
    [Arguments(Browsers.Firefox)]
    [Arguments(Browsers.WebKit)]
    [Timeout(Browsers.TimeoutMilliseconds)]
    public async Task LostDataIsReported(string engine, CancellationToken cancellationToken)
    {
        await using var site = await SecureSite.StartAsync(sample);
        using var profile = new Profile();
        await using var context = await browsers.StartAsync(engine, profile.Path);
        var (tab, _) = await SampleTab.OpenAsync(context, site.Address);
        cancellationToken.ThrowIfCancellationRequested();
        _ = await tab.Page.EvaluateAsync(
            """
            () => new Promise((resolve, reject) => {
                const request = indexedDB.deleteDatabase("ReactiveDB");
                request.onsuccess = () => resolve();
                request.onerror = () => reject(request.error);
            })
            """);
        await Assert.That(await tab.ReloadPageAsync()).Contains("BROWSER_STORAGE_FAIL: 1 visits were saved, but only 0 are stored.");
    }

    /// <summary>An image of the earlier package opens, its first save wins against another tab, and the earlier module is locked out.</summary>
    /// <param name="engine">Browser engine.</param>
    /// <param name="cancellationToken">Test deadline.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Browsers.Chromium)]
    [Arguments(Browsers.Firefox)]
    [Arguments(Browsers.WebKit)]
    [Timeout(Browsers.TimeoutMilliseconds)]
    public async Task ImagesOfTheEarlierPackageOpen(string engine, CancellationToken cancellationToken)
    {
        await using var site = await SecureSite.StartAsync(sample);
        using var profile = new Profile();
        await using var context = await browsers.StartAsync(engine, profile.Path);
        var page = await context.NewPageAsync();
        _ = await page.GotoAsync(new Uri(site.Address, "/empty").AbsoluteUri);
        _ = await page.EvaluateAsync(
            """
            images => new Promise((resolve, reject) => {
                const request = indexedDB.open("ReactiveDB", 1);
                request.onupgradeneeded = () => request.result.createObjectStore("checkpoints");
                request.onerror = () => reject(request.error);
                request.onsuccess = () => {
                    const transaction = request.result.transaction("checkpoints", "readwrite");
                    for (const [name, image] of Object.entries(images))
                        transaction.objectStore("checkpoints").put(Uint8Array.from(atob(image), character => character.charCodeAt(0)), name);
                    transaction.oncomplete = () => { request.result.close(); resolve(); };
                    transaction.onabort = () => reject(transaction.error);
                };
            })
            """,
            new Dictionary<string, string>
            {
                ["notes.dbrx"] = Convert.ToBase64String(await NotesImageAsync(cancellationToken)),
                ["legacy.dbrx"] = Convert.ToBase64String(await File.ReadAllBytesAsync(PublishedSample.LegacyCheckpoint, cancellationToken)),
            });

        // Open both handles before either tab records a visit or writes a revision.
        const string legacyNote = "from the earlier package";
        const string firstNote = "first tab";
        const string secondNote = "second tab";
        var openOnly = new UriBuilder(site.Address) { Query = "recordVisit=false" }.Uri;
        var (first, firstNotes) = await SampleTab.OpenAsync(context, openOnly);
        var (second, secondNotes) = await SampleTab.OpenAsync(context, openOnly);
        await Assert.That(firstNotes).IsEqualTo(legacyNote);
        await Assert.That(secondNotes).IsEqualTo(legacyNote);

        _ = await first.StorageAsync(Add, firstNote);
        _ = await second.StorageAsync(Add, secondNote);
        var outcomes = await Task.WhenAll(first.StorageAsync(Save), second.StorageAsync(Save));
        var firstWon = outcomes[0] == Saved;
        await Assert.That(outcomes[firstWon ? 0 : 1]).IsEqualTo(Saved);
        await Assert.That(outcomes[firstWon ? 1 : 0]).StartsWith(Conflict);

        // A fresh handle sees the winner, and the original visit and separate legacy image survived.
        var (reopened, status) = await SampleTab.OpenAsync(context, site.Address);
        await Assert.That(status).IsEqualTo(Passed(SecondVisit));
        var expectedNotes = firstWon ? $"{firstNote}, {legacyNote}" : $"{legacyNote}, {secondNote}";
        await Assert.That(await reopened.StorageAsync(List)).IsEqualTo(expectedNotes);
        var refusal = await page.EvaluateAsync<string>(
            """
            () => new Promise(resolve => {
                const request = indexedDB.open("ReactiveDB", 1);
                request.onsuccess = () => { request.result.close(); resolve("opened"); };
                request.onerror = () => resolve(request.error.name);
            })
            """);
        await Assert.That(refusal).IsEqualTo("VersionError");
    }

    /// <summary>A tab with older data cannot replace the notes of another tab, also when both save at the same time.</summary>
    /// <param name="engine">Browser engine.</param>
    /// <param name="cancellationToken">Test deadline.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Browsers.Chromium)]
    [Arguments(Browsers.Firefox)]
    [Arguments(Browsers.WebKit)]
    [Timeout(Browsers.TimeoutMilliseconds)]
    public async Task TwoTabsLoseNoData(string engine, CancellationToken cancellationToken)
    {
        await using var site = await SecureSite.StartAsync(sample);
        using var profile = new Profile();
        await using var context = await browsers.StartAsync(engine, profile.Path);
        var (first, _) = await SampleTab.OpenAsync(context, site.Address);
        var (second, status) = await SampleTab.OpenAsync(context, site.Address);
        await Assert.That(status).IsEqualTo(Passed(SecondVisit));

        // The first tab has not seen the visit of the second one.
        _ = await first.StorageAsync(Add, "a");
        await Assert.That(await first.StorageAsync(Save)).StartsWith(Conflict);
        await Assert.That(await first.StorageAsync(Save)).StartsWith(Conflict);
        await Assert.That(await first.StorageAsync(List)).IsEqualTo("a");
        await Assert.That(await first.StorageAsync(Reload)).IsEqualTo(string.Empty);
        _ = await first.StorageAsync(Add, "a");
        await Assert.That(await first.StorageAsync(Save)).IsEqualTo(Saved);
        cancellationToken.ThrowIfCancellationRequested();

        // Both tabs start from the same image and save at the same time.
        await Assert.That(await second.StorageAsync(Reload)).IsEqualTo("a");
        _ = await first.StorageAsync(Add, "b");
        _ = await second.StorageAsync(Add, "c");
        var outcomes = await Task.WhenAll(first.StorageAsync(Save), second.StorageAsync(Save));
        var (loser, note, winning, losing) = outcomes[0] == Saved ? (second, "c", outcomes[0], outcomes[1]) : (first, "b", outcomes[1], outcomes[0]);
        await Assert.That(winning).IsEqualTo(Saved);
        await Assert.That(losing).StartsWith(Conflict);
        _ = await loser.StorageAsync(Reload);
        _ = await loser.StorageAsync(Add, note);
        await Assert.That(await loser.StorageAsync(Save)).IsEqualTo(Saved);
        await Assert.That(await first.ReloadPageAsync()).IsEqualTo(Passed(ThirdVisit));
        await Assert.That(await first.StorageAsync(List)).IsEqualTo("a, b, c");
    }

    /// <summary>A real quota error is reported, the stored image stays unchanged, and a smaller save succeeds afterwards.</summary>
    /// <param name="engine">Browser engine.</param>
    /// <param name="cancellationToken">Test deadline.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Browsers.Chromium)]
    [Arguments(Browsers.Firefox)]
    [Arguments(Browsers.WebKit)]
    [Timeout(Browsers.TimeoutMilliseconds)]
    public async Task QuotaErrorKeepsTheStoredImage(string engine, CancellationToken cancellationToken)
    {
        await using var site = await SecureSite.StartAsync(sample);
        using var profile = new Profile();
        await using (var context = engine == Browsers.Firefox ? await browsers.StartLimitedFirefoxAsync() : await browsers.StartAsync(engine, profile.Path))
        {
            // Chromium remembers its free storage for some time, so the limit comes before the first use of the storage.
            var page = await context.NewPageAsync();
            _ = await page.GotoAsync(new Uri(site.Address, "/empty").AbsoluteUri);
            await LimitStorageAsync(engine, context, page, site.Address);
            var (tab, _) = await SampleTab.OpenAsync(context, site.Address);
            _ = await tab.StorageAsync(Add, KeptNote);
            await Assert.That(await tab.StorageAsync(Save)).IsEqualTo(Saved);
            cancellationToken.ThrowIfCancellationRequested();
            var outcome = await tab.StorageAsync("ExceedQuotaAsync", TextMegabytes);
            await Console.Out.WriteLineAsync($"{engine}: {outcome}".AsMemory(), cancellationToken);
            await Assert.That(outcome).StartsWith("refused: ");
            await Assert.That(outcome).Contains("quota", StringComparison.OrdinalIgnoreCase);
            if (engine != Browsers.WebKit)
            {
                await AssertImagesAreKeptAsync(tab);
                return;
            }
        }

        // WebKit on Linux does not open any database of the site after a quota error until the browser starts again.
        await using var restarted = await browsers.StartAsync(engine, profile.Path);
        var (reopened, _) = await SampleTab.OpenAsync(restarted, site.Address);
        await AssertImagesAreKeptAsync(reopened);
    }

    /// <summary>Requires that all images are as before the quota error, and that they can be saved again.</summary>
    /// <param name="tab">Tab after the error.</param>
    /// <returns>Completion of the check.</returns>
    private static async Task AssertImagesAreKeptAsync(SampleTab tab)
    {
        await Assert.That(await tab.StorageAsync("CheckQuotaImageAsync")).IsEqualTo("unchanged, and saved again");
        await Assert.That(await tab.ReloadPageAsync()).Contains("BROWSER_STORAGE_PASS");
        await Assert.That(await tab.StorageAsync(List)).IsEqualTo(KeptNote);
    }

    /// <summary>Leaves less free storage than the test needs.</summary>
    /// <param name="engine">Browser engine.</param>
    /// <param name="context">Running browser.</param>
    /// <param name="page">Tab of the site.</param>
    /// <param name="address">Address of the site.</param>
    /// <returns>Completion of the limit.</returns>
    private static async Task LimitStorageAsync(string engine, IBrowserContext context, IPage page, Uri address)
    {
        if (engine == Browsers.Chromium)
        {
            var session = await context.NewCDPSessionAsync(page);
            _ = await session.SendAsync("Storage.overrideQuotaForOrigin", new() { ["origin"] = address.AbsoluteUri, ["quotaSize"] = ChromiumQuotaBytes });
        }
        else
        {
            // WebKit has a fixed quota of about 1 GB, and Firefox does not go below 10 MB. Another database of the origin uses most of it.
            // Four megabytes stay free, because WebKit needs some space to open a database at all.
            _ = await page.EvaluateAsync(
                """
                async () => {
                    const megabyte = 1024 * 1024;
                    const block = new Uint8Array(16 * megabyte);
                    for (let offset = 0; offset < block.length; offset += 65536) crypto.getRandomValues(block.subarray(offset, offset + 65536));
                    const database = await new Promise((resolve, reject) => {
                        const request = indexedDB.open("filler", 1);
                        request.onupgradeneeded = () => request.result.createObjectStore("blocks", { autoIncrement: true });
                        request.onsuccess = () => resolve(request.result);
                        request.onerror = () => reject(request.error);
                    });
                    for (const [size, free] of [[block.length, 1], [megabyte, 4]]) {
                        const { quota, usage } = await navigator.storage.estimate();
                        for (let count = Math.floor((quota - usage) / size) - free; count > 0; count--)
                            await new Promise((resolve, reject) => {
                                const transaction = database.transaction("blocks", "readwrite");
                                transaction.oncomplete = () => resolve();
                                transaction.onabort = () => reject(transaction.error);
                                transaction.objectStore("blocks").put(block.slice(0, size));
                            });
                    }
                    database.close();
                }
                """);
        }
    }

    /// <summary>Describes a successful check of the sample.</summary>
    /// <param name="visit">Number of this visit.</param>
    /// <returns>Text of the page.</returns>
    private static string Passed(int visit) =>
        $"BROWSER_STORAGE_PASS: visit {visit}, {visit - 1} earlier visits kept, early checkpoint contains 'original'.";

    /// <summary>Creates the notes that a user of the earlier package has stored.</summary>
    /// <param name="cancellationToken">Test deadline.</param>
    /// <returns>Complete image.</returns>
    private static async Task<byte[]> NotesImageAsync(CancellationToken cancellationToken)
    {
        var database = new Database();
        await database.ExecuteSqlAsync("CREATE TABLE visits (id INTEGER PRIMARY KEY)", cancellationToken);
        await database.ExecuteSqlAsync("CREATE TABLE notes (text TEXT)", cancellationToken);
        await database.ExecuteSqlAsync("INSERT INTO visits VALUES (1)", cancellationToken);
        await database.ExecuteSqlAsync("INSERT INTO notes VALUES ('from the earlier package')", cancellationToken);
        await using var image = new MemoryStream();
        await DatabaseBackup.WriteToStreamAsync(database.Current, image, new(), cancellationToken);
        return image.ToArray();
    }
}
