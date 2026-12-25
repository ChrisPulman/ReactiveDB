// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Transfer;

namespace ReactiveDB.UI.Tests.Data.Transfer;

/// <summary>Checks comparisons of columns that only SQL Server has.</summary>
public sealed class SqlServerCompareTests
{
    /// <summary>A row version differs in every database, so it is no difference until the user selects the column.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task RowVersionsAreNoDifference()
    {
        await using var left = await Servers.TryOpenAsync(Servers.SqlServer);
        await using var right = await Servers.TryOpenAsync(Servers.SqlServer);
        if (left is null || right is null)
        {
            return;
        }

        const string table = "CREATE TABLE parts (id int PRIMARY KEY, name nvarchar(20), version rowversion); INSERT INTO parts (id, name) VALUES (1, N'a'), (2, N'b')";
        _ = await left.Session.ExecuteAsync(table, CancellationToken.None);
        _ = await right.Session.ExecuteAsync($"{table}; UPDATE parts SET name = N'c' WHERE id = 2; UPDATE parts SET name = N'a' WHERE id = 1", CancellationToken.None);
        var plan = ComparePlan.Suggest(await OpenAsync(left), await OpenAsync(right));
        await Assert.That(await ChangedAsync(plan)).IsEqualTo(1);
        await Assert.That(await ChangedAsync(plan with { Columns = ["name", "version"] })).IsGreaterThan(1);
    }

    /// <summary>Opens a side.</summary>
    /// <param name="scope">Database.</param>
    /// <returns>The side.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task<CompareTable> OpenAsync(ServerScope scope) =>
        CompareTable.OpenAsync(new(scope.Session, new(CatalogKind.Table, "parts", scope.Schema)), CancellationToken.None);

    /// <summary>Counts the changed rows.</summary>
    /// <param name="plan">Comparison.</param>
    /// <returns>The number of rows.</returns>
    private static async Task<long> ChangedAsync(ComparePlan plan)
    {
        using var store = new DifferenceStore(plan);
        await store.FillAsync(new Progress<CompareCounts>(), CancellationToken.None);
        return store.Counts.Changed;
    }
}
