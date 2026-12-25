// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Code;

namespace ReactiveDB.UI.Tests.State.Code;

/// <summary>Checks parameters and dangerous statements of scripts.</summary>
public sealed class CodeParametersTests
{
    /// <summary>Parameters are told from operators, casts, variables and named arguments, and those without a name receive one.</summary>
    /// <param name="language">Language.</param>
    /// <param name="sql">Script.</param>
    /// <param name="labels">Expected labels.</param>
    /// <param name="sent">Expected text for the source.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("PostgreSql", "SELECT $1, $name, $$ $2 $$, x$3 WHERE a = ?", "$1 $name", "SELECT @p1, @name, $$ $2 $$, x$3 WHERE a = @p1")]
    [Arguments("PostgreSql", "SELECT a ? 'x', (a) ?| b, a @? '$.x', a ?& c, a->?", "Parameter 1", "SELECT a ? 'x', (a) ?| b, a @? '$.x', a ?& c, a->@p1")]
    [Arguments(nameof(CodeLanguage.Native), "SELECT $a, $b, $a, '$c' -- $d", "$a $b", "SELECT $a, $b, $a, '$c' -- $d")]
    [Arguments(nameof(CodeLanguage.Native), "SELECT ?; SELECT ?, $2", "Parameter 1 Parameter 2", "SELECT $p1; SELECT $p2, $p2")]
    [Arguments(nameof(CodeLanguage.Native), "SELECT :a, @b, $a, [1, 2][1:2], {k:a}, {'k':a}, x::int, y[:n]", ":a @b", "SELECT $a, $b, $a, [1, 2][1:2], {k:a}, {'k':a}, x::int, y[:n]")]
    [Arguments(nameof(CodeLanguage.SqlServer), "SELECT :a, @b, geography::Parse(c)", ":a @b", "SELECT @a, @b, geography::Parse(c)")]
    [Arguments(nameof(CodeLanguage.MySql), "SELECT :a, @b; mark: LOOP", ":a @b", "SELECT @a, @b; mark: LOOP")]
    [Arguments(nameof(CodeLanguage.PostgreSql), "SELECT a::int, :b, @c, d[1:n], e @> f FROM g", ":b @c", "SELECT a::int, :b, @c, d[1:n], e @> f FROM g")]
    [Arguments(nameof(CodeLanguage.PostgreSql), "CREATE FUNCTION f(a int) RETURNS int AS $$ SELECT :b $$ LANGUAGE sql", "", "CREATE FUNCTION f(a int) RETURNS int AS $$ SELECT :b $$ LANGUAGE sql")]
    [Arguments(nameof(CodeLanguage.Sqlite), "SELECT :a, @p, $c, ?, ?7", ":a @p $c Parameter 1 ?7", "SELECT :a, @p, $c, @parameter1, @parameter7")]
    [Arguments(nameof(CodeLanguage.MySql), "SET @a = 1; SELECT @a, @b, @@version, ?, @c := 2", "@b Parameter 1", "SET @a = 1; SELECT @a, @b, @@version, @p1, @c := 2")]
    [Arguments(nameof(CodeLanguage.SqlServer), "DECLARE @a int = 1, @b int; EXEC p @c = @d; SELECT @a, @e", "@d @e", "DECLARE @a int = 1, @b int; EXEC p @c = @d; SELECT @a, @e")]
    [Arguments(nameof(CodeLanguage.Native), "PREPARE q AS SELECT $1, $2; EXECUTE q(1, ?)", "Parameter 1", "PREPARE q AS SELECT $1, $2; EXECUTE q(1, $p1)")]
    [Arguments(nameof(CodeLanguage.PostgreSql), "prepare q(int) AS SELECT $1; EXECUTE q(2)", "", "prepare q(int) AS SELECT $1; EXECUTE q(2)")]
    [Arguments(nameof(CodeLanguage.SqlServer), "CREATE PROCEDURE p @a int AS SELECT @a", "", "CREATE PROCEDURE p @a int AS SELECT @a")]
    public async Task FindsParameters(string language, string sql, string labels, string sent)
    {
        var found = CodeParameters.Read(CodeScannerTests.Syntax(language), sql, NativeWords.Set());
        await Assert.That(string.Join(' ', found.Items.ConvertAll(static item => item.Label))).IsEqualTo(labels);
        await Assert.That(found.Sql).IsEqualTo(sent);
    }

    /// <summary>Places of mistakes are found again although names were inserted.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConvertsPlaces()
    {
        const string sql = "SELECT ? + ?, missing";
        var found = CodeParameters.Read(CodeSyntax.Native, sql, NativeWords.Set());
        await Assert.That(found.Original(found.Sql.IndexOf("missing", StringComparison.Ordinal))).IsEqualTo(sql.IndexOf("missing", StringComparison.Ordinal));
        await Assert.That(found.Original(0)).IsEqualTo(0);
    }

    /// <summary>Statements that remove or change everything are found with their target.</summary>
    /// <param name="sql">Script.</param>
    /// <param name="expected">Expected descriptions.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("DELETE FROM a.b", "Delete every row of b")]
    [Arguments("DELETE FROM a WHERE id = 1; UPDATE a SET b = (SELECT 1 FROM c WHERE d)", "Change every row of a")]
    [Arguments("WITH x AS (DELETE FROM a WHERE b) UPDATE \"c d\" SET e = 1", "Change every row of c d")]
    [Arguments("TRUNCATE TABLE a; DROP TABLE IF EXISTS b; DROP MATERIALIZED VIEW c", "Delete every row of a;Drop table b;Drop view c")]
    [Arguments("ALTER TABLE a DROP COLUMN b; ALTER TABLE a ALTER c DROP DEFAULT; ALTER TABLE a DROP CONSTRAINT d", "Drop column b")]
    [Arguments("DROP TABLE a, s.b CASCADE; TRUNCATE TABLE c, ONLY d RESTART IDENTITY", "Drop table a;Drop table b;Delete every row of c;Delete every row of d")]
    [Arguments("ALTER TABLE a DROP COLUMN b, DROP COLUMN IF EXISTS c; ALTER TABLE a DROP PARTITION p", "Drop column b;Drop column c;Drop partition p")]
    [Arguments("EXPLAIN ANALYZE DELETE FROM a; EXPLAIN (ANALYZE, BUFFERS) UPDATE a SET b = 1", "Delete every row of a;Change every row of a")]
    [Arguments("WITH gone AS (DELETE FROM a RETURNING *) SELECT * FROM gone WHERE b", "Delete every row of a")]
    [Arguments("WITH kept AS (UPDATE a SET b = 1 WHERE c RETURNING *) DELETE FROM d WHERE e", "")]
    [Arguments("SELECT 'DELETE FROM a'; EXPLAIN DELETE FROM a; CREATE TABLE a (b int); -- DROP TABLE a", "")]
    public async Task FindsRisks(string sql, string expected) =>
        await Assert.That(string.Join(';', CodeRisks.Find(CodeSyntax.PostgreSql, sql).ConvertAll(static risk => $"{risk.Verb} {risk.Target}"))).IsEqualTo(expected);

    /// <summary>Typed values are converted, and wrong ones explain the expected form.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConvertsValues()
    {
        const long number = 12;
        await Assert.That(Value("12", ParameterType.Automatic)).IsEqualTo(number);
        await Assert.That(Value("012", ParameterType.Automatic)).IsEqualTo("012");
        await Assert.That(Value("012", ParameterType.Number)).IsEqualTo(number);
        await Assert.That(Value("1.50", ParameterType.Automatic)?.ToString()).IsEqualTo("1.50");
        await Assert.That(Value("1e300", ParameterType.Automatic)).IsEqualTo(1e300);
        await Assert.That(Value("2026-02-03 04:05", ParameterType.Automatic)).IsEqualTo(new DateTime(2026, 2, 3, 4, 5, 0, DateTimeKind.Unspecified));
        await Assert.That(Value("true", ParameterType.Automatic) is true).IsTrue();
        await Assert.That(Value("true", ParameterType.Text)).IsEqualTo("true");
        await Assert.That(Value("x", ParameterType.Null)).IsNull();
        await Assert.That(static () => Value("x", ParameterType.Number)).Throws<InputException>();
        await Assert.That(static () => Value("31.12.2026", ParameterType.Date)).Throws<InputException>();

        static object? Value(string text, ParameterType type) => new ParameterInput(text, type).Value();
    }
}
