// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks null comparison semantics and parameter numbering in live scans.</summary>
public sealed class LiveScanNullTests
{
    /// <summary>Integer value used after the null filters.</summary>
    private const int Number = 42;

    /// <summary>Number of bound non-null filter values.</summary>
    private const int ParameterCount = 2;

    /// <summary>Table used by the live scan fixtures.</summary>
    private const string Table = "events";

    /// <summary>Combines null and database-null filters with later parameterized comparisons.</summary>
    /// <param name="dialect">Provider selection.</param>
    /// <param name="prefix">Qualified and quoted table name.</param>
    /// <param name="open">Opening identifier quote.</param>
    /// <param name="close">Closing identifier quote.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("sqlite", "\"main\".\"events\"", "\"", "\"")]
    [Arguments("postgres", "\"main\".\"events\"", "\"", "\"")]
    [Arguments("mysql", "`main`.`events`", "`", "`")]
    [Arguments("sqlserver", "[main].[events]", "[", "]")]
    public async Task NullFiltersPreserveLaterParameterIndexes(string dialect, string prefix, string open, string close)
    {
        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        var options = new RelationalScan
        {
            Filters =
            [
                new("a", RelationalComparison.Equal, null),
                new("b", RelationalComparison.NotEqual, null),
                new("c", RelationalComparison.Equal, DBNull.Value),
                new("d", RelationalComparison.NotEqual, DBNull.Value),
                new("e", RelationalComparison.GreaterThan, Number),
                new("f", RelationalComparison.Equal, "text"),
            ],
        };
        var rows = await Scan(dialect, database, options).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(0);
        await Assert.That(connection.Commands.Count).IsEqualTo(1);
        var command = connection.Commands[0];
        var where = $"{prefix}.{open}a{close} IS NULL AND {prefix}.{open}b{close} IS NOT NULL AND "
            + $"{prefix}.{open}c{close} IS NULL AND {prefix}.{open}d{close} IS NOT NULL AND "
            + $"{prefix}.{open}e{close} > @p4 AND {prefix}.{open}f{close} = @p5";
        await Assert.That(command.CommandText.Contains(where, StringComparison.Ordinal)).IsTrue();
        await Assert.That(command.Parameters.Count).IsEqualTo(ParameterCount);
        await Assert.That(command.Parameters["@p4"].Value).IsEqualTo(Number);
        await Assert.That(command.Parameters["@p5"].Value).IsEqualTo("text");
    }

    /// <summary>Rejects ordered comparisons against null before opening a connection.</summary>
    /// <param name="comparison">Ordered comparison.</param>
    /// <param name="databaseNull">Whether the value is DBNull instead of CLR null.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(RelationalComparison.LessThan, false)]
    [Arguments(RelationalComparison.LessThan, true)]
    [Arguments(RelationalComparison.LessThanOrEqual, false)]
    [Arguments(RelationalComparison.LessThanOrEqual, true)]
    [Arguments(RelationalComparison.GreaterThan, false)]
    [Arguments(RelationalComparison.GreaterThan, true)]
    [Arguments(RelationalComparison.GreaterThanOrEqual, false)]
    [Arguments(RelationalComparison.GreaterThanOrEqual, true)]
    public async Task OrderedNullComparisonIsRejected(RelationalComparison comparison, bool databaseNull)
    {
        var opened = false;
        var database = new RelationalDatabase(() =>
        {
            opened = true;
            return new RecordingConnection();
        });
        var options = new RelationalScan { Filters = [new("a", comparison, databaseNull ? DBNull.Value : null)] };
        await Assert.That(() => SqliteLive.ScanAsync(database, Table, "main", options, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(opened).IsFalse();
    }

    /// <summary>Starts a live scan for the selected provider.</summary>
    /// <param name="dialect">Provider selection.</param>
    /// <param name="database">Recording database.</param>
    /// <param name="options">Scan filters.</param>
    /// <returns>Stream of rows.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The provider selection is unknown.</exception>
    private static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Scan(string dialect, RelationalDatabase database, RelationalScan options) => dialect switch
    {
        "sqlite" => SqliteLive.ScanAsync(database, Table, "main", options, CancellationToken.None),
        "postgres" => PostgreSqlLive.ScanAsync(database, Table, "main", options, CancellationToken.None),
        "mysql" => MySqlLive.ScanAsync(database, Table, "main", options, CancellationToken.None),
        "sqlserver" => SqlServerLive.ScanAsync(database, Table, "main", options, CancellationToken.None),
        _ => throw new ArgumentOutOfRangeException(nameof(dialect)),
    };
}
