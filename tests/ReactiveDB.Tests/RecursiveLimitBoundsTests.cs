// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the SQL session settings for recursive query limits.</summary>
public sealed class RecursiveLimitBoundsTests
{
    /// <summary>Both inclusive integer boundaries are accepted for every recursive limit.</summary>
    /// <param name="name">The setting name.</param>
    /// <param name="value">The boundary value.</param>
    /// <param name="cancellationToken">Test cancellation.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("recursive_max_iterations", 1)]
    [Arguments("recursive_max_iterations", int.MaxValue)]
    [Arguments("recursive_max_rows", 1)]
    [Arguments("recursive_max_rows", int.MaxValue)]
    [Arguments("recursive_max_bytes", 1)]
    [Arguments("recursive_max_bytes", int.MaxValue)]
    public async Task Assignment_InclusiveBoundaries_AcceptsValue(string name, int value, CancellationToken cancellationToken)
    {
        var database = new Database();
        await database.ExecuteSqlAsync($"SET {name} = {value}", cancellationToken);
        var row = await database.Current.QuerySql($"SELECT current_setting('{name}') AS value", cancellationToken).SingleAsync(cancellationToken);
        var setting = await Assert.That(row["value"]).IsTypeOf<int>();
        await Assert.That(setting).IsEqualTo(value);
    }

    /// <summary>Invalid assignments fail and preserve the prior setting.</summary>
    /// <param name="name">The setting name.</param>
    /// <param name="cancellationToken">Test cancellation.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("recursive_max_iterations")]
    [Arguments("recursive_max_rows")]
    [Arguments("recursive_max_bytes")]
    public async Task Assignment_InvalidValue_ThrowsAndPreservesSetting(string name, CancellationToken cancellationToken)
    {
        const int previous = 42;
        var database = new Database();
        await database.ExecuteSqlAsync($"SET {name} = {previous}", cancellationToken);
        foreach (var value in new[] { "0", "-1", "2147483648", "999999999999999999999999999999", "1.5", "'1'" })
        {
            await Assert.That(async () => await database.ExecuteSqlAsync($"SET {name} = {value}", cancellationToken)).Throws<FormatException>();
            var row = await database.Current.QuerySql($"SELECT current_setting('{name}') AS value", cancellationToken).SingleAsync(cancellationToken);
            await Assert.That(row["value"]).IsEqualTo(previous);
        }
    }
}
