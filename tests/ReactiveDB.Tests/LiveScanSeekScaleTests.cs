// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks bounded keyset SQL size and parameter naming.</summary>
public sealed class LiveScanSeekScaleTests
{
    /// <summary>Maximum supported ordering key count.</summary>
    private const int MaxKeys = 32;

    /// <summary>Half of the maximum key count for comparing SQL growth.</summary>
    private const int HalfKeys = 16;

    /// <summary>Upper multiple separating linear from quadratic SQL growth.</summary>
    private const int GrowthLimit = 3;

    /// <summary>Number of bounds and additional parameters.</summary>
    private const int Pair = 2;

    /// <summary>Page size used to verify parameter coexistence.</summary>
    private const long PageSize = 10;

    /// <summary>Fractional part of each lower boundary.</summary>
    private const decimal AfterFraction = 0.25M;

    /// <summary>Fractional part of each upper boundary.</summary>
    private const decimal BeforeFraction = 0.75M;

    /// <summary>Fixture table name.</summary>
    private const string Table = "events";

    /// <summary>Fixture schema name.</summary>
    private const string Schema = "main";

    /// <summary>Accepts 32 keys, binds each boundary uniquely and produces linear-size SQL.</summary>
    /// <param name="dialectValue">Relational dialect enum value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    public async Task MaximumKeysHaveLinearSqlAndDistinctParameters(int dialectValue)
    {
        var dialect = (RelationalDialect)dialectValue;
        var half = RelationalScanSql.Build(dialect, Table, Schema, Options(HalfKeys));
        var full = RelationalScanSql.Build(dialect, Table, Schema, Options(MaxKeys));
        await Assert.That(full.Sql.Length < half.Sql.Length * GrowthLimit).IsTrue();
        await Assert.That(full.Sql.Length > half.Sql.Length).IsTrue();
        await Assert.That(full.Parameters).IsNotNull();
        var parameters = full.Parameters!;
        await Assert.That(parameters.Count).IsEqualTo((MaxKeys * Pair) + Pair);
        await Assert.That((bool)parameters["@p0"]!).IsTrue();
        await Assert.That(parameters["@limit"]).IsEqualTo(PageSize);
        for (var i = 0; i < MaxKeys; i++)
        {
            var suffix = i.ToString(CultureInfo.InvariantCulture);
            var afterName = $"@after{suffix}";
            var beforeName = $"@before{suffix}";
            await Assert.That(parameters.ContainsKey(afterName)).IsTrue();
            await Assert.That(parameters.ContainsKey(beforeName)).IsTrue();
            await Assert.That(parameters[afterName]).IsEqualTo(i + AfterFraction);
            await Assert.That(parameters[beforeName]).IsEqualTo(i + BeforeFraction);
            await Assert.That(ContainsParameter(full.Sql, afterName)).IsTrue();
            await Assert.That(ContainsParameter(full.Sql, beforeName)).IsTrue();
        }
    }

    /// <summary>Formats generated parameter names and SQL independently of the current culture.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SqlGenerationUsesInvariantFormatting()
    {
        var options = Options(MaxKeys);
        var original = CultureInfo.CurrentCulture;
        string invariant;
        string localized;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            invariant = RelationalScanSql.Build(RelationalDialect.Sqlite, Table, Schema, options).Sql;
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ar-SA");
            localized = RelationalScanSql.Build(RelationalDialect.Sqlite, Table, Schema, options).Sql;
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }

        await Assert.That(localized).IsEqualTo(invariant);
        await Assert.That(ContainsParameter(localized, "@after31")).IsTrue();
        await Assert.That(ContainsParameter(localized, "@before31")).IsTrue();
        await Assert.That(localized.Contains("0.25", StringComparison.Ordinal)).IsFalse();
    }

    /// <summary>Creates distinct ordering keys and non-null boundary values.</summary>
    /// <param name="count">Number of keys.</param>
    /// <returns>Scan with both bounds, a filter and a limit.</returns>
    private static RelationalScan Options(int count)
    {
        var order = new RelationalOrder[count];
        var after = new object?[count];
        var before = new object?[count];
        for (var i = 0; i < count; i++)
        {
            order[i] = new($"k{i.ToString("D2", CultureInfo.InvariantCulture)}", i % Pair != 0);
            after[i] = i + AfterFraction;
            before[i] = i + BeforeFraction;
        }

        return new() { OrderBy = order, After = after, Before = before, Filters = [new("active", RelationalComparison.Equal, true)], Limit = PageSize };
    }

    /// <summary>Matches a complete numbered parameter rather than a prefix of another name.</summary>
    /// <param name="sql">Generated SQL.</param>
    /// <param name="name">Parameter name.</param>
    /// <returns>Whether the complete name occurs.</returns>
    private static bool ContainsParameter(string sql, string name)
    {
        var start = 0;
        while (true)
        {
            var index = sql.IndexOf(name, start, StringComparison.Ordinal);
            if (index < 0)
            {
                return false;
            }

            var end = index + name.Length;
            if (end == sql.Length || !char.IsAsciiDigit(sql[end]))
            {
                return true;
            }

            start = end;
        }
    }
}
