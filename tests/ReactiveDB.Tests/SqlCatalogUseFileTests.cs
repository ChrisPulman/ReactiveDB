// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks selected file catalog writes, recovery and read-only routing.</summary>
public sealed class SqlCatalogUseFileTests
{
    /// <summary>Shared persisted test text.</summary>
    private const string PersistedText = "persisted";

    /// <summary>Shared primary test text.</summary>
    private const string PrimaryText = "primary";

    /// <summary>Persists unqualified writes to the selected alias and restores the primary selection.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task SelectedFileCatalogRecoversAfterDetach()
    {
        var root = Directory.CreateTempSubdirectory();
        var token = CancellationToken.None;
        try
        {
            var primary = new Database();
            await using (var connection = new DatabaseConnection(primary, root.FullName))
            {
                _ = await connection.ExecuteSqlAsync("CREATE TABLE items (id INT PRIMARY KEY, name TEXT)", token);
                _ = await connection.ExecuteSqlAsync("INSERT INTO items VALUES (1,'primary')", token);
                _ = await connection.ExecuteSqlAsync("ATTACH 'archive.dbrx' AS archive (READ_WRITE)", token);
                _ = await connection.ExecuteSqlAsync("USE archive", token);
                _ = await connection.ExecuteSqlAsync("CREATE TABLE items (id INT PRIMARY KEY, name TEXT)", token);
                _ = await connection.ExecuteSqlAsync("INSERT INTO items VALUES (1,'initial')", token);
                _ = await connection.ExecuteSqlAsync("UPDATE items SET name = 'persisted' WHERE id = 1", token);
                await CheckNameAsync(connection, PersistedText, token);
                _ = await connection.ExecuteSqlAsync("USE reactivedb", token);
                await CheckNameAsync(connection, PrimaryText, token);
                _ = await connection.ExecuteSqlAsync("DETACH archive", token);
                await CheckNameAsync(connection, PrimaryText, token);
            }

            await using var reopened = new DatabaseConnection(primary, root.FullName);
            _ = await reopened.ExecuteSqlAsync("ATTACH 'archive.dbrx' AS restored (READ_ONLY)", token);
            _ = await reopened.ExecuteSqlAsync("USE restored", token);
            await CheckNameAsync(reopened, PersistedText, token);
            await Assert.That(async () => await reopened.ExecuteSqlAsync("INSERT INTO items VALUES (2,'denied')", token)).Throws<InvalidOperationException>();
            await Assert.That(async () => await reopened.ExecuteSqlAsync("UPDATE items SET name = 'denied'", token)).Throws<InvalidOperationException>();
            await CheckNameAsync(reopened, PersistedText, token);
            _ = await reopened.ExecuteSqlAsync("USE reactivedb", token);
            await CheckNameAsync(reopened, PrimaryText, token);
            _ = await reopened.ExecuteSqlAsync("DETACH restored", token);
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Checks an unqualified read against the currently selected catalog.</summary>
    /// <param name="connection">Catalog session.</param>
    /// <param name="expected">Expected row value.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>Completion.</returns>
    private static async Task CheckNameAsync(DatabaseConnection connection, string expected, CancellationToken token)
    {
        var row = await connection.QuerySql("SELECT name FROM items WHERE id = 1", token).SingleAsync(token);
        await Assert.That(row["name"]).IsEqualTo(expected);
    }
}
