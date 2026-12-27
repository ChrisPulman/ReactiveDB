// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Runtime.InteropServices.JavaScript;
using ReactiveDB;
using ReactiveDB.Browser;

if (!OperatingSystem.IsBrowser())
{
    throw new PlatformNotSupportedException("Run this smoke in browser WebAssembly.");
}

_ = await JSHost.ImportAsync("reactivedb-storage", "/reactivedb-storage.js", default);

var store = new IndexedDbCheckpointStore(IndexedDbJavaScript.ReadImageAsync, IndexedDbJavaScript.WriteImageAsync);

using var browser = await BrowserDatabase.OpenAsync(store, "smoke.dbrx", new(), default);

await browser.Database.ExecuteSqlAsync("CREATE TABLE IF NOT EXISTS browser_smoke (id INTEGER PRIMARY KEY, value TEXT)", default);

await browser.Database.ExecuteSqlAsync("INSERT INTO browser_smoke VALUES (1, 'indexeddb') ON CONFLICT (id) DO UPDATE SET value = 'indexeddb'", default);

var expectedVersion = browser.Database.Current.Version;

var savedVersions = await Task.WhenAll(browser.SaveAsync(default).AsTask(), browser.SaveAsync(default).AsTask());

foreach (var version in savedVersions)
{
    if (version != expectedVersion)
    {
        throw new InvalidDataException("Concurrent browser saves did not persist the expected checkpoint.");
    }
}

using var reopened = await BrowserDatabase.OpenAsync(store, "smoke.dbrx", new(), default);

var image = await reopened.ExportAsync(default);

var imported = await Database.FromCheckpointAsync(image, new(), default);

var row = await imported.Current.QuerySql("SELECT value FROM browser_smoke WHERE id = 1", default).SingleAsync();

if (!Equals(row["value"], "indexeddb"))
{
    throw new InvalidDataException("Browser persistence round trip failed.");
}
