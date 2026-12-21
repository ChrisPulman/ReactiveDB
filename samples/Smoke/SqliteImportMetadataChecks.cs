// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using ReactiveDB;

namespace Smoke;

/// <summary>Checks imported SQLite defaults and unique indexes in published applications.</summary>
internal static class SqliteImportMetadataChecks
{
    /// <summary>Imports the fixture and verifies defaults and uniqueness after migration.</summary>
    /// <param name="token">Cancellation token for the migration and queries.</param>
    /// <returns>Whether imported defaults and the unique index are enforced.</returns>
    internal static async Task<bool> VerifyAsync(CancellationToken token)
    {
        await using var stream = new MemoryStream(CreateFixture());
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, token).ConfigureAwait(false);
        var database = new Database();
        var result = await SqliteMigration.ImportTablesAsync(database, source, [], 1, token).ConfigureAwait(false);
        if (result.Rows != 1L || !result.Atomic)
        {
            return false;
        }

        _ = await database.ExecuteSqlAsync("INSERT INTO items (id, code) VALUES (2, 'new')", token).ConfigureAwait(false);
        var row = await database.Current.QuerySql("SELECT status, quantity FROM items WHERE id = 2", token).SingleAsync(token).ConfigureAwait(false);
        var index = await database.Current.QuerySql("SELECT is_unique FROM reactivedb_indexes() WHERE index_name = 'unique_code'", token).SingleAsync(token).ConfigureAwait(false);
        const long quantity = 7L;
        return row["status"] is "fresh" && row["quantity"] is quantity && index["is_unique"] is true
            && await RejectDuplicateAsync(database, token).ConfigureAwait(false)
            && await SqliteImportConstraintsChecks.VerifyAsync(token).ConfigureAwait(false);
    }

    /// <summary>Checks that an existing unique value cannot be inserted under another key.</summary>
    /// <param name="database">Migration destination.</param>
    /// <param name="token">Cancellation token for the write.</param>
    /// <returns>Whether the duplicate was rejected without publishing a new version.</returns>
    private static async Task<bool> RejectDuplicateAsync(Database database, CancellationToken token)
    {
        var before = database.Current;
        try
        {
            _ = await database.ExecuteSqlAsync("INSERT INTO items (id, code) VALUES (3, 'original')", token).ConfigureAwait(false);
            return false;
        }
        catch (InvalidOperationException)
        {
            return ReferenceEquals(before, database.Current);
        }
    }

    /// <summary>Decodes a SQLite snapshot containing literal defaults and an explicit unique index.</summary>
    /// <returns>A new snapshot image.</returns>
    private static byte[] CreateFixture()
    {
        // SQLite 512-byte pages: items(id INTEGER PRIMARY KEY, code TEXT NOT NULL,
        // status TEXT DEFAULT 'fresh', quantity INTEGER DEFAULT 7), unique_code ON items(code),
        // and one row (1, 'original', 'fresh', 7).
        const string encoded =
            "G/8FAAYkGtPcfxkUEFiEASsCxW6qRs64WT9bP29fhZq9czZIprguCZKiyFUUUpCK/fh1m9kRQVeR1qHSF8iwnRytX7/jB7rNFgo"
            + "R+vE4oAENAAAowAAAAAj9pKn+/jkBJSnkbTyWpqUyhVNhedU96dxdKxCWChpzYUrFVMCzuQpK/GCL6LLe6Qo7l5jDVWT3Yw9ws"
            + "YjqLoRpbE7l14fsAuVwnctqcvV3S6M5ItuDUyA+yZ7gmMzO9LnIlvi/HF/JUptewQmI/DN9mm30i5FIWF48OEgy23xA7f/NfbFU7Tpi9QQ=";
        using var source = new MemoryStream(Convert.FromBase64String(encoded));
        using var compressed = new BrotliStream(source, CompressionMode.Decompress);
        using var output = new MemoryStream();
        compressed.CopyTo(output);
        return output.ToArray();
    }
}
