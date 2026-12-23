// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.Tests;

/// <summary>Checks MySQL live scan SQL and parameter binding.</summary>
public sealed class LiveScanMySqlTests
{
    /// <summary>Table name containing a quoted identifier delimiter.</summary>
    private const string Table = "t`x";

    /// <summary>Fixture result column.</summary>
    private const string Value = "value";

    /// <summary>Text column used in projection, filtering and ordering.</summary>
    private const string Label = "label";

    /// <summary>Input value for the first bound filter.</summary>
    private const int Minimum = 12;

    /// <summary>Input value for the last bound filter.</summary>
    private const int Maximum = 100;

    /// <summary>Page size.</summary>
    private const long PageSize = 7;

    /// <summary>Rows skipped before a page.</summary>
    private const long Offset = 3;

    /// <summary>Both overloads quote every identifier and bind filter and pagination values.</summary>
    /// <param name="projected">Whether to use the typed projection overload.</param>
    /// <param name="schema">Optional schema containing a delimiter.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, null)]
    [Arguments(true, null)]
    [Arguments(false, "s`x")]
    [Arguments(true, "s`x")]
    public async Task Scan_QuotesAndBindsFilters(bool projected, string? schema)
    {
        var connection = CreateConnection();
        var database = MySqlLive.Connect(() => connection);
        var options = new RelationalScan
        {
            Columns = ["i`d", Label],
            Filters =
            [
                new("i`d", RelationalComparison.GreaterThanOrEqual, Minimum),
                new(Label, RelationalComparison.NotEqual, DBNull.Value),
                new("flag", RelationalComparison.Equal, null),
                new("i`d", RelationalComparison.LessThan, Maximum),
            ],
            OrderBy = [new(Label, true), new("i`d", false)],
            Offset = Offset,
            Limit = PageSize,
        };
        if (projected)
        {
            var result = await MySqlLive.ScanAsync(database, Table, schema, options, static row => row.GetInt32(0), CancellationToken.None).ToArrayAsync();
            await Assert.That(result.Length).IsEqualTo(1);
            await Assert.That(result[0]).IsEqualTo(Minimum);
        }
        else
        {
            var result = await MySqlLive.ScanAsync(database, Table, schema, options, CancellationToken.None).ToArrayAsync();
            await Assert.That(result.Length).IsEqualTo(1);
            await Assert.That(result[0][Value]).IsEqualTo(Minimum);
        }

        var target = schema is null ? "`t``x`" : "`s``x`.`t``x`";
        var selection = $"SELECT {target}.`i``d`, {target}.`label` FROM {target} WHERE {target}.`i``d` >= @p0 ";
        var conditions = $"AND {target}.`label` IS NOT NULL AND {target}.`flag` IS NULL AND {target}.`i``d` < @p3 ";
        var ordering = $"ORDER BY {target}.`label` DESC, {target}.`i``d` ASC LIMIT @limit OFFSET @offset";
        var expected = selection + conditions + ordering;
        var command = connection.Commands[0];
        await Assert.That(command.CommandText).IsEqualTo(expected);
        const int count = 4;
        await Assert.That(command.Parameters.Count).IsEqualTo(count);
        await Assert.That(command.Parameters["@p0"].Value).IsEqualTo(Minimum);
        await Assert.That(command.Parameters["@p3"].Value).IsEqualTo(Maximum);
        await Assert.That(command.Parameters["@limit"].Value).IsEqualTo(PageSize);
        await Assert.That(command.Parameters["@offset"].Value).IsEqualTo(Offset);
        await Assert.That(command.Disposed).IsTrue();
        await Assert.That(connection.Disposed).IsTrue();
    }

    /// <summary>Offset without a limit uses MySQL's maximum limit; zero offset emits no pagination.</summary>
    /// <param name="offset">Number of rows to skip.</param>
    /// <param name="suffix">Expected pagination clause.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0L, "")]
    [Arguments(Offset, " LIMIT 18446744073709551615 OFFSET @offset")]
    public async Task Scan_OffsetWithoutLimit(long offset, string suffix)
    {
        var connection = CreateConnection();
        var database = MySqlLive.Connect(() => connection);
        var options = new RelationalScan { OrderBy = [new("value", false)], Offset = offset };
        _ = await MySqlLive.ScanAsync(database, Table, null, options, CancellationToken.None).ToArrayAsync();
        var command = connection.Commands[0];
        await Assert.That(command.CommandText).IsEqualTo($"SELECT * FROM `t``x` ORDER BY `t``x`.`value` ASC{suffix}");
        await Assert.That(command.Parameters.Count).IsEqualTo(offset == 0 ? 0 : 1);
        if (offset > 0)
        {
            await Assert.That(command.Parameters["@offset"].Value).IsEqualTo(offset);
        }
    }

    /// <summary>Provides a single provider row for both scan overloads.</summary>
    /// <returns>Recording connection with one integer row.</returns>
    private static RecordingConnection CreateConnection()
    {
        var results = new DataTable();
        _ = results.Columns.Add(Value, typeof(int));
        _ = results.Rows.Add(Minimum);
        return new RecordingConnection { Results = results };
    }
}
