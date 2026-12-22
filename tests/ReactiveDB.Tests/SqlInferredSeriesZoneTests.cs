// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks inferred temporal series whose arguments all come from an outer row.</summary>
public sealed class SqlInferredSeriesZoneTests
{
    /// <summary>The number of inclusive half-second samples.</summary>
    private const int SampleCount = 3;

    /// <summary>The spacing between samples in milliseconds.</summary>
    private const int StepMilliseconds = 500;

    /// <summary>Checks UTC normalization, typed samples, and inclusive boundaries.</summary>
    /// <returns>The test completion.</returns>
    [Test]
    public async Task ZonedOuterArguments()
    {
        const string sql = """
            SELECT g.i FROM (VALUES (TIMESTAMPTZ '2024-01-01 02:00:00+02',TIMESTAMPTZ '2024-01-01 02:00:01+02',INTERVAL 500 MILLISECOND)) t(a,b,s)
            CROSS JOIN LATERAL generate_series(t.a,t.b,t.s) WITH ORDINALITY g(i,p) ORDER BY g.p
            """;
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        var start = DateTimeOffset.Parse("2024-01-01T00:00:00+00:00", System.Globalization.CultureInfo.InvariantCulture);
        await Assert.That(rows.Length).IsEqualTo(SampleCount);
        for (var index = 0; index < rows.Length; index++)
        {
            var actual = await Assert.That(rows[index]["i"]).IsTypeOf<DateTimeOffset>();
            await Assert.That(actual).IsEqualTo(start.AddMilliseconds(index * StepMilliseconds));
            await Assert.That(actual.Offset).IsEqualTo(TimeSpan.Zero);
        }
    }

    /// <summary>Checks ascending and descending subday timestamp intervals.</summary>
    /// <param name="descending">Whether the outer interval is negative.</param>
    /// <returns>The test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task SubdayOuterArguments(bool descending)
    {
        const string early = "2024-01-01 00:00:00";
        const string late = "2024-01-01 00:00:01";
        var first = descending ? late : early;
        var last = descending ? early : late;
        var step = descending ? -StepMilliseconds : StepMilliseconds;
        var sql = $"""
            SELECT g.i FROM (VALUES (TIMESTAMP '{first}',TIMESTAMP '{last}',INTERVAL '{step} milliseconds')) t(a,b,s)
            CROSS JOIN LATERAL generate_series(t.a,t.b,t.s) WITH ORDINALITY g(i,p) ORDER BY g.p
            """;
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        var start = DateTime.Parse(first, System.Globalization.CultureInfo.InvariantCulture);
        await Assert.That(rows.Length).IsEqualTo(SampleCount);
        for (var index = 0; index < rows.Length; index++)
        {
            var actual = await Assert.That(rows[index]["i"]).IsTypeOf<DateTime>();
            await Assert.That(actual).IsEqualTo(start.AddMilliseconds(index * step));
        }
    }
}
