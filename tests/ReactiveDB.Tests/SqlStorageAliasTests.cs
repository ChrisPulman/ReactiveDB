// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks storage metadata for connection-scoped catalog aliases.</summary>
public sealed class SqlStorageAliasTests
{
    /// <summary>Native Query.</summary>
    private const string NativeQuery = "SELECT * FROM reactivedb_database_size()";

    /// <summary>Display Query.</summary>
    private const string DisplayQuery = "PRAGMA database_size";

    /// <summary>Catalog Field.</summary>
    private const string CatalogField = "database_name";

    /// <summary>Memory Field.</summary>
    private const string MemoryField = "memory_usage";

    /// <summary>Scratch Alias.</summary>
    private const string ScratchAlias = "scratch";

    /// <summary>Shared Slots.</summary>
    private const int SharedSlots = 6;

    /// <summary>All Catalogs.</summary>
    private const int AllCatalogs = 3;

    /// <summary>Pair Count.</summary>
    private const int PairCount = 2;

    /// <summary>Storage metadata includes each alias in ordinal order, regardless of the selected catalog.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StorageListsAliasesAndCountsSharedDatabaseForEachName()
    {
        var primary = new Database();
        var shared = new Database();
        var token = CancellationToken.None;
        _ = await primary.ExecuteSqlAsync("CREATE TABLE items (id INTEGER, value INTEGER)", token);
        _ = await primary.ExecuteSqlAsync("INSERT INTO items VALUES (1, 2)", token);
        _ = await shared.ExecuteSqlAsync("CREATE TABLE items (id INTEGER, value INTEGER, extra INTEGER)", token);
        _ = await shared.ExecuteSqlAsync("INSERT INTO items VALUES (1, 2, 3), (4, 5, 6)", token);
        await using var connection = new DatabaseConnection(primary);
        await connection.AttachAsync("zulu", shared, false, token);
        await connection.AttachAsync("Alpha", shared, false, token);
        _ = await connection.ExecuteSqlAsync("USE zulu", token);

        var native = await connection.QuerySql(NativeQuery, token).ToArrayAsync(token);
        var pragma = await connection.QuerySql(DisplayQuery, token).ToArrayAsync(token);
        await AssertRowsAsync(native, [SqlInformation.Catalog, "Alpha", "zulu"], [(long)(PairCount * IntPtr.Size), (long)(SharedSlots * IntPtr.Size), (long)(SharedSlots * IntPtr.Size)]);
        await Assert.That(pragma.Length).IsEqualTo(AllCatalogs);
        for (var i = 0; i < pragma.Length; i++)
        {
            await Assert.That(pragma[i][CatalogField]).IsEqualTo(native[i][CatalogField]);
            await Assert.That(pragma[i][MemoryField]).IsEqualTo($"{native[i][MemoryField]} bytes");
        }
    }

    /// <summary>A query captures its catalog snapshot before a later detach.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CapturedQueriesSurviveDetach()
    {
        var token = CancellationToken.None;
        var shared = new Database();
        _ = await shared.ExecuteSqlAsync("CREATE TABLE items (id INTEGER)", token);
        _ = await shared.ExecuteSqlAsync("INSERT INTO items VALUES (1)", token);
        await using var connection = new DatabaseConnection(new Database());
        await connection.AttachAsync(ScratchAlias, shared, false, token);
        var capturedNative = connection.QuerySql(NativeQuery, token);
        var capturedPragma = connection.QuerySql(DisplayQuery, token);
        await connection.DetachAsync(ScratchAlias, token);

        var native = await capturedNative.ToArrayAsync(token);
        var pragma = await capturedPragma.ToArrayAsync(token);
        await AssertRowsAsync(native, [SqlInformation.Catalog, ScratchAlias], [0L, (long)IntPtr.Size]);
        await Assert.That(pragma.Length).IsEqualTo(PairCount);
        await Assert.That(pragma[1][CatalogField]).IsEqualTo(ScratchAlias);
        await Assert.That(pragma[1][MemoryField]).IsEqualTo($"{IntPtr.Size} bytes");
        await AssertRowsAsync(await connection.QuerySql(NativeQuery, token).ToArrayAsync(token), [SqlInformation.Catalog], [0L]);
        var currentPragma = await connection.QuerySql(DisplayQuery, token).ToArrayAsync(token);
        await Assert.That(currentPragma.Length).IsEqualTo(1);
        await Assert.That(currentPragma[0][CatalogField]).IsEqualTo(SqlInformation.Catalog);
    }

    /// <summary>Checks ordered names and numeric byte estimates.</summary>
    /// <param name="rows">Rows returned by the native catalog function.</param>
    /// <param name="names">Expected catalog names.</param>
    /// <param name="bytes">Expected memory estimates.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertRowsAsync(IReadOnlyDictionary<string, object?>[] rows, string[] names, long[] bytes)
    {
        await Assert.That(rows.Length).IsEqualTo(names.Length);
        for (var i = 0; i < rows.Length; i++)
        {
            await Assert.That(rows[i][CatalogField]).IsEqualTo(names[i]);
            await Assert.That(rows[i][MemoryField]).IsEqualTo(bytes[i]);
        }
    }
}
