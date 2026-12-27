// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks where a select-list alias can omit AS, and which text keeps its meaning.</summary>
public sealed class SelectAliasSyntaxTests
{
    /// <summary>Marks each place where AS is inserted.</summary>
    private const char Mark = '^';

    /// <summary>Adds AS before an alias after each kind of complete expression.</summary>
    /// <param name="marked">Statement with a mark before each alias.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT a ^x, t.b ^y, -a ^z FROM t")]
    [Arguments("SELECT a + b ^total, count(*) ^n FROM t GROUP BY 1")]
    [Arguments("SELECT 1 ^one, 1.5 ^d, .5 ^h, 1e3 ^e, 'q' ^q, $$a b$$ ^r, E'a' ^s, NULL ^n, ? ^p")]
    [Arguments("SELECT $1 ^p, $name ^q")]
    [Arguments("SELECT CAST(a AS BIGINT) ^c, a::DECIMAL(5,2) ^d, a::INTEGER[] ^e FROM t")]
    [Arguments("SELECT upper(s)^u, [1][1]^v, {'k': 1}^w FROM t")]
    [Arguments("SELECT rank() OVER (ORDER BY a) ^r, sum(a) OVER w ^s FROM t WINDOW w AS (ORDER BY a)")]
    [Arguments("SELECT CASE WHEN a = 1 THEN CASE a WHEN 1 THEN 2 END ELSE 3 END ^k FROM t")]
    [Arguments("SELECT (SELECT max(a) ^m FROM t) ^best, EXISTS (SELECT 1 ^z) ^e")]
    [Arguments("SELECT a ^\"x y\", b ^\"from\" FROM t")]
    [Arguments("SELECT 5! ^f, 5 != 4 ^g")]
    [Arguments("SELECT a ^time, b ^zone, c ^to, d ^interval, e ^day FROM t")]
    [Arguments("SELECT filter ^f, at ^g, offset ^h, end ^i, t.from ^j, over ^k FROM t")]
    [Arguments("SELECT 1 ^a; SELECT 2 ^b;")]
    [Arguments("select 1 ^a union select 2 ^b intersect select 3 ^c")]
    [Arguments("SELECT a AS b, c ^d FROM t")]
    [Arguments("SELECT a AS from, c ^d FROM t")]
    [Arguments("SELECT a /* x */ ^b, c -- y\n ^d FROM t")]
    [Arguments("SELECT a/* x */^b FROM t")]
    [Arguments("SELECT 1 ^a USING SAMPLE 10%")]
    [Arguments("SELECT 1 ^a) SELECT 2 ^b")]
    public async Task InsertsKeyword(string marked)
    {
        var sql = marked.Replace(Mark.ToString(), string.Empty, StringComparison.Ordinal);
        var expected = marked;
        for (var index = expected.IndexOf(Mark); index >= 0; index = expected.IndexOf(Mark))
        {
            var separator = char.IsWhiteSpace(expected[index - 1]) ? string.Empty : " ";
            expected = $"{expected[..index]}{separator}AS {expected[(index + 1)..]}";
        }

        await Assert.That(SqlSelectAliases.Normalize(sql, CancellationToken.None)).IsEqualTo(expected);
    }

    /// <summary>Keeps operators, predicates, typed literals, stars and interval units.</summary>
    /// <param name="marked">Statement with a mark before each alias.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT a COLLATE nocase, a COLLATE nocase ^c FROM t")]
    [Arguments("SELECT a AT TIME ZONE 'UTC', a AT TIME ZONE z, a AT TIME ZONE z ^c FROM t")]
    [Arguments("SELECT a::TIMESTAMP WITH TIME ZONE, a::TIMESTAMP WITH TIME ZONE ^c FROM t")]
    [Arguments("SELECT a IS NULL, a IS NOT NULL ^b, a IS UNKNOWN ^c FROM t")]
    [Arguments("SELECT a IS DISTINCT FROM b, a IS NOT DISTINCT FROM b ^c FROM t")]
    [Arguments("SELECT a IN (1), a NOT IN (1) ^b, a NOT BETWEEN 1 AND 2 ^c FROM t")]
    [Arguments("SELECT a LIKE 'x' ESCAPE '!' ^b, a NOT SIMILAR TO 'x' ^c, a SIMILAR TO b ^d FROM t")]
    [Arguments("SELECT count(*) FILTER (WHERE a > 1), count(*) FILTER (a > 1) ^n FROM t")]
    [Arguments("SELECT mode() WITHIN GROUP (ORDER BY a), mode() WITHIN GROUP (ORDER BY a) ^m FROM t")]
    [Arguments("SELECT DATE '2024-01-01', DATE '2024-01-01' ^d")]
    [Arguments("SELECT INTERVAL 1 day, INTERVAL 1 day ^d, INTERVAL '1' day, INTERVAL '1' days ^e")]
    [Arguments("SELECT INTERVAL '1 day', INTERVAL '1 day' ^d, INTERVAL '1 day'::VARCHAR ^e")]
    [Arguments("SELECT INTERVAL a day, INTERVAL t.a day ^b, INTERVAL a::INTEGER day ^c, INTERVAL abs(a) day ^d FROM t")]
    [Arguments("SELECT INTERVAL (a) day, INTERVAL -1 day, INTERVAL +1 day ^c FROM t")]
    [Arguments("SELECT interval, interval ^i, interval * a ^j, interval IS NULL ^k FROM t")]
    [Arguments("SELECT *, t.*, * EXCLUDE a, * EXCEPT (a), * REPLACE (1 AS a), a * b ^c FROM t")]
    [Arguments("SELECT DISTINCT a FROM t")]
    [Arguments("SELECT DISTINCT a ^b FROM t")]
    [Arguments("SELECT DISTINCT ON (a) b FROM t")]
    [Arguments("SELECT DISTINCT ON (a, b) c ^d FROM t")]
    [Arguments("SELECT a FROM t x WHERE a = 1 ORDER BY a DESC")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task KeepsPostfixSyntax(string marked) => InsertsKeyword(marked);

    /// <summary>Finds select lists in definitions, copies, writes and RETURNING clauses, but not columns with the same names, after an incomplete statement.</summary>
    /// <param name="marked">Statement with a mark before each alias.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CREATE VIEW v AS SELECT a ^b FROM t")]
    [Arguments("CREATE TABLE c AS (SELECT a ^b FROM t)")]
    [Arguments("CREATE MACRO m(p) AS TABLE SELECT p ^b")]
    [Arguments("PREPARE q AS SELECT a ^b FROM t")]
    [Arguments("COPY (SELECT a ^b FROM t) TO 'x.csv'")]
    [Arguments("FROM t SELECT a ^b, c")]
    [Arguments("FROM t LIMIT 1 SELECT a ^b")]
    [Arguments("INSERT INTO t SELECT 1 ^a ON CONFLICT DO NOTHING RETURNING a ^b, c")]
    [Arguments("INSERT INTO t SELECT 1 ^a RETURNING a ^b")]
    [Arguments("INSERT INTO t VALUES (1) RETURNING *, a ^b")]
    [Arguments("INSERT INTO t DEFAULT VALUES RETURNING a ^b")]
    [Arguments("UPDATE t SET a = CASE WHEN b THEN 1 END RETURNING a ^b")]
    [Arguments("UPDATE t SET a = 'x' RETURNING a ^b")]
    [Arguments("DELETE FROM t WHERE a = b RETURNING a ^b")]
    [Arguments("CREATE TABLE t (select INTEGER, b INTEGER)")]
    [Arguments("CREATE TABLE t (returning INTEGER, b INTEGER)")]
    [Arguments("ALTER TABLE t RENAME COLUMN returning TO x")]
    [Arguments("UPDATE t SET returning = b COLLATE nocase WHERE returning COLLATE nocase = 'x'")]
    [Arguments("UPDATE t SET b = 1 WHERE select COLLATE nocase = 'x'")]
    [Arguments("INSERT INTO t (a, returning) VALUES (1, 2)")]
    [Arguments("WITH s AS (SELECT 1 ^k) SELECT k ^m FROM s")]
    [Arguments("SELECT returning ^r FROM t")]
    [Arguments("SELECT select COLLATE nocase FROM t")]
    [Arguments("INSERT INTO t VALUES (1, 2)")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FindsSelectLists(string marked) => InsertsKeyword($"SELECT 1 ^z, (2; {marked}");

    /// <summary>Leaves malformed items as written, so that the parser reports them.</summary>
    /// <param name="sql">Statement without a valid implicit alias.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT 1 FORM t")]
    [Arguments("SELECT a b c FROM t")]
    [Arguments("SELECT a \"b\" \"c\" FROM t")]
    [Arguments("SELECT a b 1 FROM t")]
    [Arguments("SELECT a b + 1 FROM t")]
    [Arguments("SELECT a b (1) FROM t")]
    [Arguments("SELECT a b AS c FROM t")]
    [Arguments("SELECT a AS b c FROM t")]
    [Arguments("SELECT AS b FROM t")]
    [Arguments("SELECT ALL a FROM t")]
    [Arguments("SELECT 1x")]
    [Arguments("SELECT ?x")]
    [Arguments("SELECT a null FROM t")]
    [Arguments("SELECT a left FROM t")]
    [Arguments("SELECT a isnull FROM t")]
    [Arguments("SELECT a::DOUBLE PRECISION FROM t")]
    [Arguments("SELECT a order FROM t")]
    [Arguments("SELECT a at FROM t")]
    [Arguments("SELECT a over FROM t")]
    [Arguments("SELECT a end FROM t")]
    [Arguments("SELECT a when FROM t")]
    [Arguments("SELECT * x FROM t")]
    [Arguments("SELECT CASE WHEN a THEN 1 x FROM t")]
    [Arguments("SELECT CASE WHEN a THEN 1 null END FROM t")]
    [Arguments("SELECT f(a b) FROM t")]
    [Arguments("SELECT INTERVAL '1 day' x year FROM t")]
    [Arguments("SELECT a returning FROM t")]
    [Arguments("UPDATE t SET a = 1 RETURNING a b c")]
    public async Task LeavesMalformedItems(string sql) =>
        await Assert.That(SqlSelectAliases.Normalize(sql, CancellationToken.None)).IsSameReferenceAs(sql);

    /// <summary>Lists without an implicit alias return the same text, and a list after them is still read.</summary>
    /// <param name="marked">Statement with a mark before each alias.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT a, t.b, 1.5, *, t.* FROM t")]
    [Arguments("SELECT a AS b,c as d from t x")]
    [Arguments("SELECT a")]
    [Arguments("SELECT a AS b; UPDATE t SET a = 1 RETURNING a AS b, c")]
    [Arguments("SELECT a FROM (SELECT b ^c FROM t) q")]
    [Arguments("SELECT a FROM t; SELECT b ^c FROM t")]
    [Arguments("SELECT a AS FROM, b ^c FROM t")]
    [Arguments("SELECT 1AS FROM, b ^c FROM t")]
    [Arguments("SELECT a AS , b ^c FROM t")]
    [Arguments("SELECT alias FROM t")]
    [Arguments("SELECT a. FROM ^b FROM t")]
    [Arguments("SELECT é ^b, bé ^c FROM t")]
    [Arguments("SELECT a ^b$ FROM t")]
    [Arguments("SELECT a ^FROM$ FROM t")]
    [Arguments("SELECT , b ^c FROM t")]
    [Arguments("SELECT a) SELECT b ^c")]
    [Arguments("SELECT (((a))) ^c, (SELECT (SELECT (SELECT (SELECT (SELECT (SELECT (SELECT (SELECT (SELECT (SELECT a ^b) ^x) ^x) ^x) ^x) ^x) ^x) ^x) ^x) ^x) ^x, (d) ^e FROM t")]
    [Arguments("INSERT INTO t SELECT a FROM u RETURNING a ^b")]
    [Arguments("SELECT a ^b FROM t WHERE c = 'apple' AND d = 'RETURNING x y'")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ReadsPlainLists(string marked) => KeepsPostfixSyntax(marked);

    /// <summary>A malformed token fails in the scan before and after a complete list, but not without a list.</summary>
    /// <param name="malformed">Malformed end of a statement.</param>
    /// <param name="message">Reported error.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("/* x", "Unclosed SQL block comment.")]
    [Arguments("E'x", "Unterminated escape string.")]
    [Arguments("e'\\", "Incomplete escape.")]
    public async Task ReportsMalformedTokens(string malformed, string message)
    {
        foreach (var list in new[] { "SELECT a FROM t WHERE ", "SELECT a b FROM t WHERE ", "UPDATE t SET a = 1 RETURNING a, " })
        {
            await Assert.That(() => SqlSelectAliases.Normalize($"{list}{malformed}", CancellationToken.None)).Throws<FormatException>().WithMessage(message);
        }

        var plain = $"UPDATE t SET a = {malformed}";
        await Assert.That(SqlSelectAliases.Normalize(plain, CancellationToken.None)).IsSameReferenceAs(plain);
    }

    /// <summary>Only a comment or an escape string at the start of a word can make the scan fail.</summary>
    /// <param name="sql">Text.</param>
    /// <param name="expected">Whether the scan can fail.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a = 'apple' AND b = 'e'''", true)]
    [Arguments("a = 'apple' AND b = 'pie'", false)]
    [Arguments("E'x'", true)]
    [Arguments("a / b * c -- d", false)]
    [Arguments("a /* b */", true)]
    [Arguments("", false)]
    public async Task FindsTextThatCanFail(string sql, bool expected) => await Assert.That(SqlComments.CanFail(sql)).IsEqualTo(expected);

    /// <summary>A second pass finds nothing to change, and long scans can be cancelled.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IsIdempotentAndCancels()
    {
        var once = SqlSelectAliases.Normalize("SELECT a b, c \"d\" FROM t", CancellationToken.None);
        await Assert.That(once).IsEqualTo("SELECT a AS b, c AS \"d\" FROM t");
        await Assert.That(SqlSelectAliases.Normalize(once, CancellationToken.None)).IsSameReferenceAs(once);
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        await Assert.That(() => SqlSelectAliases.Normalize(once, source.Token)).Throws<OperationCanceledException>();
        await Assert.That(() => SqlSelectAliases.Normalize("SELECT a FROM t", source.Token)).Throws<OperationCanceledException>();
        await Assert.That(SqlSelectAliases.Normalize("DELETE FROM t", source.Token)).IsEqualTo("DELETE FROM t");
    }
}
