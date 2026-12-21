// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks selected catalog lifetimes and eagerly captured query snapshots.</summary>
public sealed class SqlCatalogUseLifetimeTests
{
    /// <summary>Shared first test text.</summary>
    private const string FirstText = "first";

    /// <summary>Shared second test text.</summary>
    private const string SecondText = "second";

    /// <summary>Shared USE first test text.</summary>
    private const string UseFirstText = "USE first";

    /// <summary>Shared SELECT i FROM t test text.</summary>
    private const string SelectIFromTText = "SELECT i FROM t";

    /// <summary>Shared USE second test text.</summary>
    private const string UseSecondText = "USE second";

    /// <summary>Checks switching and detaching do not rebind a previously captured unqualified query.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CapturedSelectionSurvivesSwitchDetachAndDispose()
    {
        var connection = new DatabaseConnection(new Database());
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> captured;
        try
        {
            await connection.AttachAsync(FirstText, await CreateAsync("1"), false, CancellationToken.None);
            await connection.AttachAsync(SecondText, await CreateAsync("2"), false, CancellationToken.None);
            _ = await connection.ExecuteSqlAsync(UseFirstText, CancellationToken.None);
            captured = connection.QuerySql(SelectIFromTText, CancellationToken.None);
            _ = await connection.ExecuteSqlAsync(UseSecondText, CancellationToken.None);
            await connection.DetachAsync(FirstText, CancellationToken.None);
            var current = await connection.QuerySql(SelectIFromTText, CancellationToken.None).SingleAsync();
            const long secondValue = 2;
            await Assert.That(Convert.ToInt64(current["i"])).IsEqualTo(secondValue);
        }
        finally
        {
            await connection.DisposeAsync();
        }

        var previous = await captured.SingleAsync();
        await Assert.That(Convert.ToInt64(previous["i"])).IsEqualTo(1L);
        await Assert.That(async () => await connection.ExecuteSqlAsync(UseSecondText, CancellationToken.None)).Throws<ObjectDisposedException>();
    }

    /// <summary>Checks selected detach rejection and later attachments preserve the active catalog.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SelectedCatalogRemainsAttached()
    {
        await using var connection = new DatabaseConnection(new Database());
        await connection.AttachAsync(FirstText, await CreateAsync("1"), false, CancellationToken.None);
        _ = await connection.ExecuteSqlAsync(UseFirstText, CancellationToken.None);
        await Assert.That(async () => await connection.DetachAsync(FirstText, CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(async () => await connection.ExecuteSqlAsync("DETACH first", CancellationToken.None)).Throws<InvalidOperationException>();
        await connection.AttachAsync(SecondText, await CreateAsync("2"), false, CancellationToken.None);
        var row = await connection.QuerySql(SelectIFromTText, CancellationToken.None).SingleAsync();
        await Assert.That(Convert.ToInt64(row["i"])).IsEqualTo(1L);
    }

    /// <summary>Checks a pre-cancelled USE leaves the previous selection intact.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreCancellationPreservesSelection()
    {
        await using var connection = new DatabaseConnection(new Database());
        await connection.AttachAsync(FirstText, await CreateAsync("1"), false, CancellationToken.None);
        await connection.AttachAsync(SecondText, await CreateAsync("2"), false, CancellationToken.None);
        _ = await connection.ExecuteSqlAsync(UseFirstText, CancellationToken.None);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await connection.ExecuteSqlAsync(UseSecondText, cancellation.Token)).Throws<OperationCanceledException>();
        var row = await connection.QuerySql(SelectIFromTText, CancellationToken.None).SingleAsync();
        await Assert.That(Convert.ToInt64(row["i"])).IsEqualTo(1L);
    }

    /// <summary>Creates a borrowed catalog with one distinguishable row.</summary>
    /// <param name="value">Integer SQL literal.</param>
    /// <returns>The populated catalog.</returns>
    private static async Task<Database> CreateAsync(string value)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (i INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync($"INSERT INTO t VALUES ({value})", CancellationToken.None);
        return database;
    }
}
