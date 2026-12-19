// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace ReactiveDB.Tests;

/// <summary>Regressions for bounded column operation scanning.</summary>
public sealed class ColumnCallScannerTests
{
    /// <summary>Second source value.</summary>
    private const int Two = 2;

    /// <summary>Third source value.</summary>
    private const int Three = 3;

    /// <summary>Checks token offsets against the former matcher on valid SQL text.</summary>
    /// <param name="text">Expression to scan.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("COLUMNS(*)")]
    [Arguments("uNpAcK \t\r\n(COLUMNS (*)) + COLUMNS\u0085(*)")]
    [Arguments("xCOLUMNS(*) _UNPACK(*) 1COLUMNS(*) éCOLUMNS(*) \u0301COLUMNS(*)")]
    [Arguments("COLUMNSx(*) UNPACKx(*) COLUMNS UNPACK")]
    [Arguments("COLUMN\u017f(*) UNPAC\u212a(*) columnS(*) unpack(*)")]
    [Arguments("\u200cCOLUMNS(*) \u200dUNPACK(*) \u01c5COLUMNS(*) \u02b0COLUMNS(*) \u203fUNPACK(*)")]
    [Arguments("'COLUMNS(*)' + 'it''s UNPACK(*)' + COLUMNS(*) + ''")]
    [Arguments("COLUMNS \t x + UNPACK \t x + COLUMNS ")]
    [Arguments("COLUMNS\u001c(*) + COLUMNS\u2003(*)")]
    public async Task PreservesOriginalTokens(string text)
    {
        var original = new Regex(@"'(?:[^']|'')*'|(?:\bUNPACK|\bCOLUMNS)\s*\(", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking, TimeSpan.FromSeconds(1));
        var expected = new List<string>();
        foreach (var match in original.EnumerateMatches(text))
        {
            if (text[match.Index] != '\'')
            {
                expected.Add($"{match.Index}:{match.Length}");
            }
        }

        await Assert.That(string.Join(',', Scan(text))).IsEqualTo(string.Join(',', expected));
    }

    /// <summary>Ignores escaped and unterminated quoted identifiers and literals.</summary>
    /// <param name="text">Quoted text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("\"COLUMNS(*)\"")]
    [Arguments("\"a\"\"UNPACK(*)\"")]
    [Arguments("\"COLUMNS(*)")]
    [Arguments("'UNPACK(*)")]
    [Arguments("'")]
    [Arguments("\"")]
    public async Task ProtectsQuotedText(string text)
    {
        await Assert.That(Scan(text).Count).IsEqualTo(0);
        var columns = new SqlColumns(new SqlStar(["a"], ["a"]));
        await Assert.That(columns.Filter(text)).IsEqualTo(text);
        await Assert.That(columns.Keys([text])[0]).IsEqualTo(text);
        await Assert.That(columns.Project([text])[0]).IsEqualTo(text);
    }

    /// <summary>Finds calls following a quoted identifier at the original index.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ResumesAfterQuotes()
    {
        const string prefix = "\"COLUMNS(\"\"x\" + 'UNPACK(' + ";
        await Assert.That(string.Join(',', Scan($"{prefix}COLUMNS(*)"))).IsEqualTo($"{prefix.Length}:8");
    }

    /// <summary>Rejects invalid cursor positions through span bounds validation.</summary>
    /// <param name="cursor">Invalid cursor.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(-1)]
    [Arguments(2)]
    public async Task RejectsInvalidCursor(int cursor) =>
        await Assert.That(() => SqlColumnCalls.TryNext("x", ref cursor, out _)).Throws<ArgumentOutOfRangeException>();

    /// <summary>Treats a null string as an empty span.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptySpan()
    {
        var cursor = 0;
        await Assert.That(SqlColumnCalls.TryNext(default, ref cursor, out var index)).IsFalse();
        await Assert.That(index).IsEqualTo(-1);
        await Assert.That(cursor).IsEqualTo(0);
    }

    /// <summary>Scans long near-matches and escaped literals without a regex timeout.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LongPathologicalText()
    {
        const int repetitions = 100_000;
        var prefix = string.Concat(Enumerable.Repeat("xCOLUMNS( COLUMNSx( 'it''s UNPACK(' \"COLUMNS(\" ", repetitions));
        await Assert.That(string.Join(',', Scan($"{prefix}COLUMNS(*)"))).IsEqualTo($"{prefix.Length}:8");
    }

    /// <summary>Reproduces the exact lambda query previously timing out in Unpack.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task ExactLambdaSelection() => GroupingAssertions.CheckAsync(
        "SELECT COLUMNS(lambda c: c LIKE 's%') FROM (VALUES (1, 2, 3)) t(sales, id, stock)",
        [[1, Three]]);

    /// <summary>Preserves shorthand and full argument splices with whitespace and mixed case.</summary>
    /// <param name="expression">Function argument expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("*cOlUmNs \t(*)")]
    [Arguments("uNpAcK \t(COLUMNS(*))")]
    [Arguments("NULL, *COLUMNS(*)")]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task ArgumentSplices(string expression) => GroupingAssertions.CheckAsync(
        $"SELECT coalesce({expression}) FROM (VALUES (NULL, 2, 3), (1, NULL, 3)) t(a, b, c)",
        [[Two], [1]]);

    /// <summary>Collects original offsets and token lengths without retaining input spans.</summary>
    /// <param name="text">Expression.</param>
    /// <returns>Token descriptions.</returns>
    private static List<string> Scan(string text)
    {
        var result = new List<string>();
        var cursor = 0;
        while (SqlColumnCalls.TryNext(text, ref cursor, out var index))
        {
            result.Add($"{index}:{cursor - index}");
        }

        return result;
    }
}
