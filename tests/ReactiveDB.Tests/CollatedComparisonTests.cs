// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that conditional, membership and quantified comparisons use every explicit collation.</summary>
public sealed class CollatedComparisonTests
{
    /// <summary>Diagnostic of two different explicit collations.</summary>
    private const string Conflict = "Conflicting collations.";

    /// <summary>Diagnostic of a comparison with a value that is not text.</summary>
    private const string TextOperands = "COLLATE requires text operands.";

    /// <summary>Diagnostic of a range over a subquery that has no collation of its own.</summary>
    private const string Range = "A quantified range comparison needs its collation on the subquery column.";

    /// <summary>Two spellings and another word, reused as a derived table.</summary>
    private const string Words = "(SELECT v COLLATE nocase AS v FROM (VALUES ('a'), ('A'), ('b')) t(v)) w";

    /// <summary>Set membership and conditional comparisons take the collation from either side.</summary>
    /// <param name="sql">Collated statement.</param>
    /// <param name="expected">Rendered result.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("SELECT 'A' COLLATE nocase IN (SELECT 'a')", "True")]
    [Arguments("SELECT 'A' COLLATE nocase NOT IN (SELECT 'a')", "False")]
    [Arguments("SELECT 'A' COLLATE nocase = ANY (SELECT 'a')", "True")]
    [Arguments("SELECT 'A' COLLATE nocase = SOME (SELECT 'a')", "True")]
    [Arguments("SELECT 'A' COLLATE nocase <> ALL (SELECT 'a')", "False")]
    [Arguments("SELECT 'A' IN (SELECT 'a' COLLATE nocase)", "True")]
    [Arguments("SELECT 'A' = ANY (SELECT 'a' COLLATE nocase)", "True")]
    [Arguments("SELECT 'A' <> ALL (SELECT 'a' COLLATE nocase)", "False")]
    [Arguments("SELECT 'A' COLLATE nocase IN (SELECT 'a' COLLATE nocase)", "True")]
    [Arguments("SELECT 'A' COLLATE binary IN (SELECT 'a') AS x, 'a' COLLATE binary IN (SELECT 'a') AS y", "False, True")]
    [Arguments("SELECT 'é' COLLATE noaccent IN (SELECT 'e')", "True")]
    [Arguments("SELECT 'é' COLLATE nfc IN (SELECT 'e' || chr(769))", "True")]
    [Arguments("SELECT 'c' COLLATE nocase IN (SELECT v FROM (VALUES ('a'), (NULL)) t(v))", "NULL")]
    [Arguments("SELECT 'A' COLLATE nocase IN (SELECT v FROM (VALUES ('a'), (NULL)) t(v))", "True")]
    [Arguments("SELECT CAST(NULL AS VARCHAR) COLLATE nocase IN (SELECT 'a')", "NULL")]
    [Arguments("SELECT 'A' <= ALL (SELECT 'a' COLLATE nocase) AS x, 'B' > ANY (SELECT 'a' COLLATE nocase) AS y", "True, True")]
    [Arguments("SELECT 'A' = ALL (SELECT 'a' COLLATE nocase) AS x, 'A' <> ANY (SELECT 'a' COLLATE nocase) AS y", "True, False")]
    [Arguments("SELECT 'a' COLLATE binary > ALL (SELECT 'A')", "True")]
    [Arguments($"SELECT count(*) FROM {Words} WHERE v IN (SELECT 'A')", "2")]
    [Arguments($"SELECT count(*) FROM {Words} WHERE v NOT IN (SELECT 'A')", "1")]
    [Arguments($"SELECT count(*) FROM (VALUES ('A')) o(k) WHERE k IN (SELECT v FROM {Words})", "1")]
    [Arguments("SELECT (SELECT 'a' COLLATE nocase) = 'A'", "True")]
    [Arguments("SELECT o.k FROM (VALUES ('A'), ('c')) o(k) WHERE o.k COLLATE nocase IN (SELECT i.v FROM (VALUES ('a')) i(v) WHERE i.v <> o.k)", "A")]
    [Arguments($"SELECT count(*) FROM {Words} WHERE EXISTS (SELECT 1 FROM (VALUES ('A')) i(x) WHERE w.v IN (SELECT i.x))", "2")]
    [Arguments("SELECT CASE 'A' COLLATE nocase WHEN 'a' THEN 1 ELSE 0 END", "1")]
    [Arguments("SELECT CASE 'A' WHEN 'a' COLLATE nocase THEN 1 ELSE 0 END", "1")]
    [Arguments("SELECT CASE 'é' COLLATE noaccent WHEN 'x' THEN 1 WHEN 'e' THEN 2 END", "2")]
    [Arguments("SELECT CASE 'A' COLLATE binary WHEN 'a' THEN 1 ELSE 0 END", "0")]
    [Arguments("SELECT CASE CAST(NULL AS VARCHAR) COLLATE nocase WHEN 'a' THEN 1 ELSE 0 END", "0")]
    [Arguments("SELECT nullif('A' COLLATE nocase, 'a')", "NULL")]
    [Arguments("SELECT nullif('A', 'a' COLLATE nocase)", "NULL")]
    [Arguments("SELECT nullif('A' COLLATE nocase, 'b'), nullif('A' COLLATE nocase, NULL), nullif(NULL, 'a' COLLATE nocase)", "A, A, NULL")]
    [Arguments("SELECT least('B' COLLATE nocase, 'a'), greatest('B' COLLATE nocase, 'a')", "a, B")]
    [Arguments("SELECT least('B', 'a' COLLATE nocase), greatest('a', NULL, 'B' COLLATE nocase)", "a, B")]
    [Arguments("SELECT least('B' COLLATE binary, 'a'), greatest('B' COLLATE binary, 'a')", "B, a")]
    [Arguments("SELECT struct_concat({'a': 'x' COLLATE nocase}, {'b': 'y'}).a = 'X'", "True")]
    [Arguments("SELECT max(k = 'A') FROM (SELECT lag(v COLLATE nocase) OVER (ORDER BY v) AS k FROM (VALUES ('a'), ('b')) t(v)) q", "True")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ComparisonsUseCollation(string sql, string expected) => CollationAssertions.CheckAsync(sql, expected);

    /// <summary>Functions that return one of their operands keep its collation.</summary>
    /// <param name="expression">Expression equal to another spelling of its result.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("coalesce('A' COLLATE nocase, 'b')")]
    [Arguments("coalesce(NULL, 'A' COLLATE nocase)")]
    [Arguments("ifnull('A' COLLATE nocase, 'b')")]
    [Arguments("if(true, 'A' COLLATE nocase, 'b')")]
    [Arguments("CASE WHEN true THEN 'A' COLLATE nocase END")]
    [Arguments("nullif('A' COLLATE nocase, 'b')")]
    [Arguments("least('A' COLLATE nocase, 'b')")]
    [Arguments("greatest('A' COLLATE nocase, NULL)")]
    [Arguments("try('A' COLLATE nocase)")]
    public async Task SelectedOperandKeepsCollation(string expression)
    {
        await CollationAssertions.CheckAsync($"SELECT {expression} = 'a'", "True");
        await CollationAssertions.CheckAsync($"SELECT k = 'a', k FROM (SELECT {expression} AS k) t", "True, A");
    }

    /// <summary>Different explicit collations and values that are not text fail like an ordinary comparison.</summary>
    /// <param name="sql">Rejected statement.</param>
    /// <param name="message">Exact diagnostic.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("SELECT 'a' COLLATE nocase IN (SELECT 'a' COLLATE noaccent)", Conflict)]
    [Arguments("SELECT 'a' COLLATE nocase NOT IN (SELECT 'a' COLLATE noaccent)", Conflict)]
    [Arguments("SELECT 'a' COLLATE nocase = ANY (SELECT 'a' COLLATE noaccent)", Conflict)]
    [Arguments("SELECT 'a' COLLATE nocase > ALL (SELECT 'a' COLLATE noaccent)", Conflict)]
    [Arguments("SELECT CASE 'a' COLLATE nocase WHEN 'a' COLLATE noaccent THEN 1 END", Conflict)]
    [Arguments("SELECT nullif('a' COLLATE nocase, 'a' COLLATE noaccent)", Conflict)]
    [Arguments("SELECT least('a' COLLATE nocase, 'a' COLLATE noaccent)", Conflict)]
    [Arguments("SELECT greatest('a' COLLATE nocase, 'b', 'a' COLLATE noaccent)", Conflict)]
    [Arguments("SELECT coalesce('a' COLLATE nocase, 'a' COLLATE noaccent)", Conflict)]
    [Arguments("SELECT CASE WHEN true THEN 'a' COLLATE nocase ELSE 'a' COLLATE noaccent END", Conflict)]
    [Arguments("SELECT v FROM (VALUES ('a')) t(v) WHERE v COLLATE nocase IN (SELECT 'a' COLLATE nfc)", Conflict)]
    [Arguments("SELECT 'a' COLLATE nocase IN (SELECT 'a' COLLATE noaccent WHERE false)", Conflict)]
    [Arguments($"SELECT (SELECT CASE w.v WHEN 'a' COLLATE noaccent THEN 1 END) FROM {Words}", Conflict)]
    [Arguments("SELECT 'a' COLLATE nocase IN (SELECT 1)", TextOperands)]
    [Arguments("SELECT 1 IN (SELECT 'a' COLLATE nocase)", TextOperands)]
    [Arguments("SELECT CASE 'a' COLLATE nocase WHEN 1 THEN 1 END", TextOperands)]
    [Arguments("SELECT nullif('a' COLLATE nocase, 1)", TextOperands)]
    [Arguments("SELECT least('a' COLLATE nocase, 1)", TextOperands)]
    [Arguments("SELECT 1 > ALL (SELECT 'a' COLLATE nocase)", TextOperands)]
    [Arguments("SELECT ({'a': 'x' COLLATE nocase}).b", "Unknown struct field 'b'.")]
    [Arguments("SELECT array_mad(['a' COLLATE nocase])", "ARRAY_MAD does not support the nocase[] collation. Use COLLATE binary to compare the original text.")]
    [Arguments("SELECT 'a' COLLATE nocase > ALL (SELECT 'z')", Range)]
    [Arguments("SELECT 'a' COLLATE nocase = ALL (SELECT 'z')", Range)]
    [Arguments("SELECT 'a' COLLATE nocase <> ANY (SELECT 'z')", Range)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RejectsUnsupportedOperands(string sql, string message) => CollationAssertions.RejectAsync(sql, message);
}
