// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cursor values and hostile identifier text remain separate from executable SQL.</summary>
public sealed class LiveScanSeekAdversarialTests
{
    /// <summary>Hostile cursor text.</summary>
    private const string Injection = "'; DROP TABLE records; --";

    /// <summary>Identifier containing every dialect delimiter and a literal dot.</summary>
    private const string Column = "a\"b`c]d.e";

    /// <summary>Binary cursor payload.</summary>
    private static readonly byte[] Binary = [0, byte.MaxValue];

    /// <summary>Quotes identifiers as single components and binds all cursor data in every dialect.</summary>
    /// <param name="dialect">Provider dialect.</param>
    /// <param name="quotedColumn">Independent expected quoted column component.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments((int)RelationalDialect.Sqlite, "\"a\"\"b`c]d.e\"")]
    [Arguments((int)RelationalDialect.PostgreSql, "\"a\"\"b`c]d.e\"")]
    [Arguments((int)RelationalDialect.MySql, "`a\"b``c]d.e`")]
    [Arguments((int)RelationalDialect.SqlServer, "[a\"b`c]]d.e]")]
    public async Task CursorValuesAreNeverSqlText(int dialect, string quotedColumn)
    {
        const long limit = 7;
        var options = new RelationalScan
        {
            Columns = [Column],
            OrderBy = [new(Column, false)],
            Filters = [new(Column, RelationalComparison.Equal, Injection)],
            After = [Injection],
            Before = [Binary],
            Limit = limit,
        };
        var result = RelationalScanSql.Build((RelationalDialect)dialect, "t.part", "s.part", options);
        await Assert.That(result.Sql.Contains(quotedColumn, StringComparison.Ordinal)).IsTrue();
        await Assert.That(result.Sql.Contains(Injection, StringComparison.Ordinal)).IsFalse();
        await Assert.That(result.Sql.Contains("DROP TABLE", StringComparison.Ordinal)).IsFalse();
        var parameters = result.Parameters!;
        await Assert.That(parameters["@p0"]).IsEqualTo(Injection);
        await Assert.That(parameters["@after0"]).IsEqualTo(Injection);
        await Assert.That(Convert.ToHexString((byte[])parameters["@before0"]!)).IsEqualTo("00FF");
        await Assert.That(parameters["@limit"]).IsEqualTo(limit);
        string[] expected = ["@p0", "@after0", "@before0", "@limit"];
        var position = 0;
        foreach (var key in parameters.Keys)
        {
            await Assert.That(key).IsEqualTo(expected[position]);
            position++;
        }

        await Assert.That(position).IsEqualTo(expected.Length);
    }

    /// <summary>NUL identifiers are rejected even when supplied only as seek ordering keys.</summary>
    /// <param name="dialect">Provider dialect.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments((int)RelationalDialect.Sqlite)]
    [Arguments((int)RelationalDialect.PostgreSql)]
    [Arguments((int)RelationalDialect.MySql)]
    [Arguments((int)RelationalDialect.SqlServer)]
    public async Task InvalidSeekIdentifierCannotEscapeValidation(int dialect)
    {
        var options = new RelationalScan { OrderBy = [new("id\0unsafe", false)], After = [Injection] };
        await Assert.That(() => RelationalScanSql.Build((RelationalDialect)dialect, "records", "main", options)).Throws<ArgumentException>();
    }
}
