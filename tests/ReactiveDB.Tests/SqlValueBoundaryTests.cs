// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks exact results of implicit text, central values and calendar positions.</summary>
public sealed class SqlValueBoundaryTests
{
    /// <summary>Compares one expression with its text form.</summary>
    /// <param name="expression">SQL expression.</param>
    /// <param name="expected">Expected text.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("'x' || TIME '03:04:05.5'", "x03:04:05.5")]
    [Arguments("concat(TIMESTAMP '2024-01-02 03:04:05.123456')", "2024-01-02 03:04:05.123456")]
    [Arguments("'d' || DATE '2024-01-02'", "d2024-01-02")]
    [Arguments("'x' || true", "xtrue")]
    [Arguments("concat(false, 1.50)", "false1.50")]
    [Arguments("DATE '2024-01-02' LIKE '2024-%'", "True")]
    [Arguments("(SELECT string_agg(d, ',') FROM (VALUES (DATE '2024-01-02')) v(d))", "2024-01-02")]
    [Arguments("(SELECT median(x) = 2e-30 FROM (VALUES (1e-30::DOUBLE), (3e-30::DOUBLE)) v(x))", "True")]
    [Arguments("(SELECT isinf(median(x)) FROM (VALUES ('Infinity'::DOUBLE), ('Infinity'::DOUBLE)) v(x))", "True")]
    [Arguments("(SELECT isnan(median(x)) FROM (VALUES ('NaN'::DOUBLE)) v(x))", "True")]
    [Arguments("(SELECT median(x) = 1.5e300 FROM (VALUES (1e300::DOUBLE), (2e300::DOUBLE)) v(x))", "True")]
    [Arguments("try_strptime('2021-W53-5', '%G-W%V-%u')", "NULL")]
    [Arguments("strptime('2020-W53-5', '%G-W%V-%u')::VARCHAR", "2021-01-01 00:00:00")]
    [Arguments("date_diff('week', DATE '2024-01-07', DATE '2024-01-08')", "1")]
    [Arguments("date_diff('week', DATE '2024-01-08', DATE '2024-01-07')", "-1")]
    [Arguments("date_diff('week', DATE '2024-01-08', DATE '2024-01-14')", "0")]
    [Arguments("date_diff('week', DATE '1969-12-28', DATE '1969-12-29')", "1")]
    [Arguments("(-85070591730234615865843651857942052864::HUGEINT * 2) % (-1)::HUGEINT", "0")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ExpressionHasExactResult(string expression, string expected) =>
        SqlCatalogTestHelpers.ReadsAsync(string.Empty, $"SELECT {expression} AS v", expected);

    /// <summary>Invalid positions and calendar weeks are format errors.</summary>
    /// <param name="sql">Query.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("SELECT split_part('a,b', ',', 0)")]
    [Arguments("SELECT split_part('ab', '', 0)")]
    [Arguments("SELECT strptime('2021-W53-5', '%G-W%V-%u')")]
    [Arguments("SELECT strptime('12001-W53-1', '%G-W%V-%u')")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task InvalidPositionIsAFormatError(string sql) => SqlCatalogTestHelpers.RejectsAsync(string.Empty, sql, typeof(FormatException));

    /// <summary>A dictionary index width above 32 bits is a format error, and a valid width decodes.</summary>
    /// <param name="width">Declared index width.</param>
    /// <param name="valid">Whether the page is valid.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments((byte)33, false)]
    [Arguments((byte)255, false)]
    [Arguments((byte)1, true)]
    public async Task DictionaryWidthIsValidated(byte width, bool valid)
    {
        // A dictionary with the integer 42, then one data page with a run of one index.
        const string prefix = "1504150815084C1502150000002A000000" + "1500150615062C150215101506150600" + "00";
        const int entry = 42;
        const string type = "INT32";
        byte[] page = [.. Convert.FromHexString(prefix), width, 2, 0];
        if (valid)
        {
            await Assert.That(ParquetPages.Decode(page, type, 0, false, 0, 1, default)[0]).IsEqualTo(entry);
            return;
        }

        await Assert.That(() => ParquetPages.Decode(page, type, 0, false, 0, 1, default)).Throws<FormatException>();
    }
}
