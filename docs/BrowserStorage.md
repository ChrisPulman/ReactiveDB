# Browser storage

Version 0.1.0-beta.1 is a prerelease for evaluation. It is not a stable release and does not promise production readiness.

```shell
dotnet add package ReactiveDB.Browser --prerelease
```

ReactiveDB.Browser uses real IndexedDB transactions to persist standalone `.dbrx` checkpoint images. It runs in browser WebAssembly and retains the existing `Database`, `WatchAsync`, SQL, transactions and reactive query APIs through `BrowserDatabase.Database`. It has no UI dependency.

The store accepts browser-owned read and write bindings. The WebAssembly sample
loads the shipped JavaScript module and passes its generated interop methods to
the constructor:

```csharp
using ReactiveDB;
using ReactiveDB.Browser;

namespace Examples;

public static class BrowserCheckpoint
{
    public static async Task<byte[]> SaveAsync(
        Func<string, Task<string>> readImageAsync,
        Func<string, string, Task> writeImageAsync,
        CancellationToken cancellationToken)
    {
        var store = new IndexedDbCheckpointStore(readImageAsync, writeImageAsync);
        using var browser = await BrowserDatabase.OpenAsync(
            store, "app.dbrx", new DatabaseSchema(), cancellationToken);
        await browser.Database.ExecuteSqlAsync("CREATE TABLE items (id INTEGER)", cancellationToken);
        await browser.SaveAsync(cancellationToken);
        return await browser.ExportAsync(cancellationToken);
    }
}
```

Copy `reactivedb-storage.js` beside your browser entry point. Import an existing standalone checkpoint using `Database.FromCheckpointAsync(bytes, schema, token)`; write those validated bytes to a store key before reopening it with BrowserDatabase to import into IndexedDB. The stream export is the same checksummed `.dbrx` representation as desktop `DatabaseBackup.WriteToStreamAsync`. The importer also understands paged checkpoint formats, including allocated generation 3 images. Provide all typed table registrations in `DatabaseSchema`.

Writes to `Database` are in memory until `SaveAsync` completes. It captures one immutable snapshot and acknowledges IndexedDB transaction completion with strict durability requested. Browser quota errors and aborted transactions propagate to the caller and retain the previous image. Cancellation is checked before starting publication; after an IndexedDB transaction starts it runs to completion so acknowledgement is unambiguous. Two overlapping saves on one `BrowserDatabase` handle are serialized; each captures its snapshot after acquiring the publication gate. A failed or canceled save leaves that gate usable for a retry. Reopening before the next successful save reads the older checkpoint; an already opened handle keeps its own recovered state. Browser eviction, private browsing and persistence policies still apply. This adapter checkpoints the whole image and does not yet implement demand-paged IndexedDB reads or a persistent transaction journal.

`IBrowserCheckpointStore` permits an application-owned backend without changing the database APIs. The built-in backend stores Uint8Array values in the `ReactiveDB` IndexedDB database, `checkpoints` object store. Base64 is used only across the JavaScript interop boundary.

## Several tabs

Every stored image has a revision, a random identifier in the `revisions` object store. `BrowserDatabase` remembers the revision that it has opened or saved. `SaveAsync` compares it with the stored one and replaces the image in the same IndexedDB transaction. The browser runs such transactions of all tabs one after another, so a tab with older data can never replace newer data. Web Locks would add nothing to this and are not used.

The save that comes too late throws `BrowserCheckpointConflictException` and changes nothing. Its data stays in the memory of its handle, and every further save of this handle fails too. Open the stored data with `ReloadAsync`, apply the change again and save:

```csharp
using ReactiveDB.Browser;

namespace Examples;

public static class TabSafeSave
{
    public static async Task<BrowserDatabase> AddAsync(BrowserDatabase browser, string insert, CancellationToken cancellationToken)
    {
        while (true)
        {
            await browser.Database.ExecuteSqlAsync(insert, cancellationToken);
            try
            {
                await browser.SaveAsync(cancellationToken);
                return browser;
            }
            catch (BrowserCheckpointConflictException)
            {
                // Another tab was first. Its data is the new base.
                var reloaded = await browser.ReloadAsync(cancellationToken);
                browser.Dispose();
                browser = reloaded;
            }
        }
    }
}
```

`ReloadAsync` returns a new handle. Subscriptions of the old `Database` do not move to it. ReactiveDB does not merge the data of two tabs, and does not tell a tab that another one has saved.

These rules also apply:

- An image that is no longer stored, for example after the browser has evicted it, is written again without a conflict.
- `IBrowserCheckpointStore.WriteAsync` replaces every image. Use it only when this is intended. `WriteVersionedAsync` with an empty revision imports an image only if the key is unused.
- An application-owned store gets this protection when it implements `IVersionedBrowserCheckpointStore`. With `IBrowserCheckpointStore` alone the last save remains, even with older data.

### Update from an earlier package

Images of earlier packages open without a conversion. The first use raises the version of the IndexedDB database from 1 to 2. A tab that still runs the earlier module can then neither read nor save, so it cannot replace newer data; reload it. Going back to an earlier package after this needs an export with `ExportAsync` first.

Deploy `reactivedb-storage.js` of the same package version. `OpenAsync` throws `InvalidOperationException` when an earlier module is still in use. The existing constructor and the two bindings `readImage` and `writeImage` are unchanged.

## Browser check

`samples/BrowserStorage` is a small notes page. At every start it compares the number of its acknowledged visits, which it keeps in local storage, with the visits in IndexedDB. It shows `BROWSER_STORAGE_PASS` with the number of earlier visits, or `BROWSER_STORAGE_FAIL` when saved data is missing. It also saves twice at the same time, waits for reactive query results, and imports a checkpoint of an early release once. With its buttons you can add and save notes in several tabs and exceed the quota. Run it with `dotnet run --project samples/BrowserStorage -f net10.0`. The WebAssembly workload is not needed for this. If the browser removes local storage and IndexedDB together, the sample starts again with visit 1.

`tests/ReactiveDB.Browser.EndToEndTests` publishes this sample and runs it in Chromium, Firefox and WebKit. See [browser runs](https://github.com/ChrisPulman/ReactiveDB/blob/main/docs/ExtendedPlatforms.md#browser-runs) for the commands, results and limits.

Portable TUnit tests in `tests/ReactiveDB.Browser.Tests` cover checkpoint recovery, reactive notifications, corrupt-image rejection, failed publication and retry, overlapping saves, conflicts and reload, and managed interop encoding, errors and cancellation boundaries. On 29 December 2026 all 21 passed on Windows x64 on each target, with complete coverage of the managed library:

| Target | Package line coverage | Package branch coverage |
| --- | --- | --- |
| `net10.0` | 82/82 (100%) | 10/10 (100%) |
| `net11.0` | 77/77 (100%) | 10/10 (100%) |
