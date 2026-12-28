# Browser storage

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

Writes to `Database` are in memory until `SaveAsync` completes. It captures one immutable snapshot and acknowledges IndexedDB transaction completion with strict durability requested. Browser quota errors and aborted transactions propagate to the caller and retain the previous image. Cancellation is checked before starting publication; after an IndexedDB transaction starts it runs to completion so acknowledgement is unambiguous. Two overlapping saves on one `BrowserDatabase` handle are serialized; each captures its snapshot after acquiring the publication gate. A failed or canceled save leaves that gate usable for a retry. Reopening before the next successful save reads the older checkpoint; an already opened handle keeps its own recovered state. Concurrent independent handles use last-writer-wins; applications should coordinate a single writer. Browser eviction, private browsing and persistence policies still apply. This adapter checkpoints the whole image and does not yet implement demand-paged IndexedDB reads or a persistent transaction journal.

`IBrowserCheckpointStore` permits an application-owned backend without changing the database APIs. The built-in backend stores Uint8Array values in the `ReactiveDB` IndexedDB database, `checkpoints` object store. Base64 is used only across the JavaScript interop boundary.

## Browser smoke

The runnable WebAssembly project `samples/BrowserStorage/BrowserStorage.csproj` creates a SQL table, issues two overlapping saves to real IndexedDB, reopens the key, exports a `.dbrx` image, imports it in memory and displays `BROWSER_STORAGE_PASS`. Run `dotnet run --project samples/BrowserStorage -f net10.0`, open its browser endpoint and inspect the page. Reload to exercise persistence across runs. This requires the .NET 10 WebAssembly workload. Portable TUnit tests in `tests/ReactiveDB.Browser.Tests` cover checkpoint recovery, reactive notifications, corrupt-image rejection, failed publication and retry, overlapping saves, older checkpoint visibility, and managed interop encoding, errors and cancellation boundaries. `IndexedDbJavaScript` contains the browser-only import call targets; the managed adapter uses injected bindings in portable tests. These tests do not establish real-browser quota or transaction-abort behavior. IndexedDB write failure is acknowledged on transaction abort, after rollback, rather than its earlier bubbling error event.

## Local verification on 27 December 2026

Windows x64 portable TUnit runs passed 13 of 13 cases on each target. The library, tests and .NET 10 WebAssembly sample built with zero warnings under `-warnaserror`. Cobertura reports showed complete coverage for the managed library.

| Target | Package line coverage | Package branch coverage |
| --- | --- | --- |
| `net10.0` | 41/41 (100%) | 4/4 (100%) |
| `net11.0` | 39/39 (100%) | 4/4 (100%) |

The WebAssembly sample owns the module import and the two generated interop declarations. A real browser is required to verify those bindings, quota exhaustion, transaction rollback, independent tabs, reload persistence and behavior across browser engines. The portable suite uses an atomic backend double to exercise the managed quota failure and retry contract.
