// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks live scan comparison SQL uses typed provider parameters.</summary>
public sealed class LiveScanComparisonTests
{
    /// <summary>Value with SQL syntax that must remain parameter data.</summary>
    private const string Injection = "x'; DROP TABLE records; --";

    /// <summary>Filter parameter name.</summary>
    private const string Parameter = "@p0";

    /// <summary>Binary parameter fixture.</summary>
    private static readonly byte[] Binary = [0, 1, byte.MaxValue];

    /// <summary>All supported comparison operators bind their operand rather than interpolating it.</summary>
    /// <param name="comparison">Comparison enum.</param>
    /// <param name="operation">SQL operator spelling.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(RelationalComparison.Equal, "=")]
    [Arguments(RelationalComparison.NotEqual, "<>")]
    [Arguments(RelationalComparison.LessThan, "<")]
    [Arguments(RelationalComparison.LessThanOrEqual, "<=")]
    [Arguments(RelationalComparison.GreaterThan, ">")]
    [Arguments(RelationalComparison.GreaterThanOrEqual, ">=")]
    public async Task ComparisonOperatorsAreParameterized(RelationalComparison comparison, string operation)
    {
        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        var options = new RelationalScan { Filters = [new("label", comparison, Injection)] };
        _ = await SqliteLive.ScanAsync(database, "records", "main", options, CancellationToken.None).ToArrayAsync();
        await Assert.That(connection.Commands.Count).IsEqualTo(1);
        var command = connection.Commands[0];
        await Assert.That(command.CommandText.Contains($" {operation} {Parameter}", StringComparison.Ordinal)).IsTrue();
        await Assert.That(command.CommandText.Contains(Injection, StringComparison.Ordinal)).IsFalse();
        await Assert.That(command.Parameters.Count).IsEqualTo(1);
        await Assert.That(command.Parameters[Parameter].Value).IsEqualTo(Injection);
    }

    /// <summary>Preserves numeric, temporal, Boolean, string and binary parameter CLR carriers.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BoundValuesKeepTheirTypes()
    {
        const int integer = 42;
        const long wide = 2_147_483_648;
        const decimal exact = 12.75M;
        const double real = 1.5;
        object[] values = [integer, wide, exact, real, true, Injection, Binary, Guid.Empty, DateTime.UnixEpoch, DateTimeOffset.UnixEpoch];
        var filters = new RelationalFilter[values.Length];
        for (var index = 0; index < values.Length; index++)
        {
            filters[index] = new("value", RelationalComparison.Equal, values[index]);
        }

        var connection = new RecordingConnection();
        var database = new RelationalDatabase(() => connection);
        _ = await SqliteLive.ScanAsync(database, "records", "main", new RelationalScan { Filters = filters }, CancellationToken.None).ToArrayAsync();
        var command = connection.Commands[0];
        await Assert.That(command.Parameters.Count).IsEqualTo(values.Length);
        for (var index = 0; index < values.Length; index++)
        {
            var parameter = command.Parameters[$"@p{index}"];
            await Assert.That(parameter.Value).IsEqualTo(values[index]);
            await Assert.That(parameter.Value!.GetType()).IsEqualTo(values[index].GetType());
        }

        await Assert.That(command.CommandText.Contains(Injection, StringComparison.Ordinal)).IsFalse();
        await Assert.That(command.CommandText.Contains("DROP TABLE", StringComparison.Ordinal)).IsFalse();
    }
}
