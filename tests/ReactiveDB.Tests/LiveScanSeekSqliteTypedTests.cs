// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Checks typed SQLite scans with a mixed-direction seek bound.</summary>
public sealed class LiveScanSeekSqliteTypedTests
{
    /// <summary>Quotes identifiers, retains unprojected keys, and binds the full after tuple.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task TypedAfterUsesMixedDirectionAndPartialProjection()
    {
        const int minimum = 3;
        const int firstBound = 7;
        const int result = 42;
        const long limit = 5;
        const int expectedParameters = 4;
        const string column = "value";
        const string secondBound = "literal' OR 1=1 --";
        const string relation = "\"s\"\"chema\".\"t\"\"able\"";
        var table = new DataTable();
        _ = table.Columns.Add(column, typeof(int));
        _ = table.Rows.Add(result);
        var connection = new RecordingConnection { Results = table };
        var database = SqliteLive.Connect(() => connection);
        var options = new RelationalScan
        {
            Columns = [column],
            Filters = [new(column, RelationalComparison.GreaterThanOrEqual, minimum)],
            OrderBy = [new("k\"one", false), new("k\"two", true)],
            After = [firstBound, secondBound],
            Limit = limit,
        };

        var stream = SqliteLive.ScanAsync(database, "t\"able", "s\"chema", options, static record => record.GetInt32(0), CancellationToken.None);
        await Assert.That(connection.Commands.Count).IsEqualTo(0);
        var rows = await stream.ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]).IsEqualTo(result);

        const string expected = $"SELECT {relation}.\"value\" FROM {relation} WHERE {relation}.\"value\" >= @p0 "
            + $"AND ({relation}.\"k\"\"one\" > @after0 OR ({relation}.\"k\"\"one\" = @after0 AND ({relation}.\"k\"\"two\" < @after1 OR {relation}.\"k\"\"two\" IS NULL))) "
            + $"ORDER BY {relation}.\"k\"\"one\" ASC, {relation}.\"k\"\"two\" DESC LIMIT @limit";
        var command = connection.Commands[0];
        await Assert.That(command.CommandText).IsEqualTo(expected);
        await Assert.That(command.Parameters.Count).IsEqualTo(expectedParameters);
        await Assert.That(command.Parameters[0].ParameterName).IsEqualTo("@p0");
        await Assert.That(command.Parameters[0].Value).IsEqualTo(minimum);
        await Assert.That(command.Parameters[1].ParameterName).IsEqualTo("@after0");
        await Assert.That(command.Parameters[1].Value).IsEqualTo(firstBound);
        await Assert.That(command.Parameters[2].ParameterName).IsEqualTo("@after1");
        await Assert.That(command.Parameters[2].Value).IsEqualTo(secondBound);
        await Assert.That(command.Parameters[3].ParameterName).IsEqualTo("@limit");
        await Assert.That(command.Parameters[3].Value).IsEqualTo(limit);
        await Assert.That(command.Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }
}
