// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
namespace ReactiveDB.Tests;

/// <summary>Exercises null series bounds.</summary>
public sealed class SqlSeriesNullTests
{
    /// <summary>Null arguments produce empty table sources.</summary>
    /// <param name="arguments">Function arguments.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("NULL")]
    [Arguments("NULL, 3")]
    [Arguments("1, NULL")]
    [Arguments("1, 3, NULL")]
    [Arguments("NULL, NULL, NULL")]
    public async Task NullBoundsProduceEmptySources(string arguments)
    {
        foreach (var function in new[] { "range", "generate_series" })
        {
            var rows = await new Database().Current.QuerySql($"SELECT * FROM {function}({arguments})", CancellationToken.None).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(0);
        }
    }
}
