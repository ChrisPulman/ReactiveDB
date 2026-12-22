// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks quoted application-table aliases through SQL.</summary>
public sealed class ApplicationTableAliasTests
{
    /// <summary>Expected value from the second call.</summary>
    private const int SecondValue = 2;

    /// <summary>Normalizes explicit and implicit quoted aliases without changing string literals.</summary>
    /// <param name="source">Quoted source alias syntax.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("AS \"leaf\"")]
    [Arguments("\"leaf\"")]
    public async Task QuotedAlias_BindsQualifiedColumnAndPreservesLiteral(string source)
    {
        var database = await CreateAsync();
        var sql = $"SELECT \"LEAF\".id AS value, '\"leaf\".id' AS text FROM app_rows(1) {source}";
        var row = await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["value"]).IsEqualTo(1);
        await Assert.That(row["text"]).IsEqualTo("\"leaf\".id");
    }

    /// <summary>Normalizes each quoted alias in a self join independently.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task QuotedAliases_KeepDistinctJoinSources()
    {
        var database = await CreateAsync();
        const string sql = "SELECT \"leftrow\".id AS a, \"rightrow\".id AS b FROM app_rows(1) AS \"leftrow\" CROSS JOIN app_rows(2) \"rightrow\"";
        var row = await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["a"]).IsEqualTo(1);
        await Assert.That(row["b"]).IsEqualTo(SecondValue);
    }

    /// <summary>Creates an activated function that returns its argument.</summary>
    /// <returns>The fixture database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var function = new ApplicationTableFunction("app_rows", [typeof(int)], [new ApplicationTableColumn("id", typeof(int))], ReadAsync);
        var database = new Database([], [new ApplicationTableExtension("readings", "1.0.0", [function])]);
        _ = await database.ExecuteSqlAsync("LOAD readings", CancellationToken.None);
        return database;
    }

    /// <summary>Returns the invocation argument in a single row.</summary>
    /// <param name="scan">Invocation scan.</param>
    /// <param name="cancellationToken">Query cancellation.</param>
    /// <returns>A single result batch.</returns>
    private static async IAsyncEnumerable<IReadOnlyList<object?[]>> ReadAsync(ApplicationTableScan scan, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await Task.CompletedTask;
        yield return new object?[][] { [scan.Arguments[0]] };
    }
}
