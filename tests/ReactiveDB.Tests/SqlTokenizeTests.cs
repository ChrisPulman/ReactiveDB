// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks lexical SQL source rows and their relational binding.</summary>
public sealed class SqlTokenizeTests
{
    /// <summary>Expected OperatorCategory literal.</summary>
    private const string OperatorCategory = "OPERATOR";

    /// <summary>Expected STRING_LITERAL token spelling.</summary>
    private const string StringLiteral = "STRING_LITERAL";

    /// <summary>Expected KEYWORD token spelling.</summary>
    private const string Keyword = "KEYWORD";

    /// <summary>Expected SELECT token spelling.</summary>
    private const string SelectWord = "SELECT";

    /// <summary>Expected IDENTIFIER token spelling.</summary>
    private const string Identifier = "IDENTIFIER";

    /// <summary>Expected NUMBER_LITERAL token spelling.</summary>
    private const string NumberLiteral = "NUMBER_LITERAL";

    /// <summary>Expected COMMENT token spelling.</summary>
    private const string Comment = "COMMENT";

    /// <summary>Retains spelling, token categories, punctuation and UTF-8 positions.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task LexicalRows()
    {
        const long numberOffset = 7;
        const long asOffset = 10;
        const long nameOffset = 13;
        const long emojiOffset = 3;
        const long operatorOffset = 8;
        const long terminatorOffset = 11;
        const long finalOffset = 20;
        await GroupingAssertions.CheckAsync(
            "SELECT * FROM sql_tokenize('SELECT 42 AS x')",
            [[0L, Keyword, SelectWord], [numberOffset, NumberLiteral, "42"], [asOffset, Keyword, "AS"], [nameOffset, Identifier, "x"]]);
        await GroupingAssertions.CheckAsync(
            "SELECT start,word FROM sql_tokenize('é 😀 + x; SELECT 1')",
            [[0L, "é"], [emojiOffset, "😀"], [operatorOffset, "+"], [asOffset, "x"], [terminatorOffset, ";"], [nameOffset, SelectWord], [finalOffset, "1"]]);
        await GroupingAssertions.CheckAsync(
            "SELECT token_type,word FROM sql_tokenize('''a''''b'' \"a\"\"b\" -- ok\n/* hi */ 1.2e-3 .5 >= §')",
            [
                [StringLiteral, "'a''b'"], [Identifier, "\"a\"\"b\""], [Comment, "-- ok"], [Comment, "/* hi */"],
                [NumberLiteral, "1.2e-3"], [NumberLiteral, ".5"], [OperatorCategory, ">="], ["UNKNOWN", "§"],
            ]);
        await GroupingAssertions.CheckAsync("SELECT * FROM sql_tokenize(NULL)", []);
        await GroupingAssertions.CheckAsync("SELECT * FROM sql_tokenize('')", []);
        await GroupingAssertions.CheckAsync("SELECT * FROM sql_tokenize('   ')", []);
        await GroupingAssertions.CheckAsync("SELECT token_type,word FROM sql_tokenize('select MiXeD')", [[Keyword, "select"], [Identifier, "MiXeD"]]);
        await GroupingAssertions.CheckAsync(
            "SELECT token_type,word FROM sql_tokenize('/* a /* b */ c */ $$x''y$$ $tag$hi$tag$ $open$unfinished')",
            [[Comment, "/* a /* b */ c */"], [StringLiteral, "$$x'y$$"], [StringLiteral, "$tag$hi$tag$"], [StringLiteral, "$open$unfinished"]]);
        await GroupingAssertions.CheckAsync("SELECT word FROM sql_tokenize('/* unfinished')", [["/* unfinished"]]);
    }

    /// <summary>Projects typed fields, aliases and filters without executing input SQL.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RelationalRows()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT word FROM sql_tokenize('DROP TABLE missing; SELECT x') WHERE token_type = 'IDENTIFIER' ORDER BY start",
            [["missing"], ["x"]]);
        await GroupingAssertions.CheckAsync("SELECT a,b,c FROM sql_tokenize('SELECT') t(a,b,c)", [[0L, Keyword, SelectWord]]);
        await GroupingAssertions.CheckAsync("SELECT typeof(start),typeof(token_type),typeof(word) FROM sql_tokenize('x')", [["BIGINT", "VARCHAR", "VARCHAR"]]);
        await GroupingAssertions.CheckAsync("SELECT word FROM range(1) CROSS JOIN sql_tokenize('x')", [["x"]]);
        await GroupingAssertions.CheckAsync("SELECT word FROM sql_tokenize('x') CROSS JOIN range(1)", [["x"]]);
    }

    /// <summary>Recognizes compound operators as one token without parsing their operands.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CompoundOperators()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT token_type,word FROM sql_tokenize('// ** && @> <@ <=> <-> ~~~')",
            [[OperatorCategory, "//"], [OperatorCategory, "**"], [OperatorCategory, "&&"], [OperatorCategory, "@>"],
             [OperatorCategory, "<@"], [OperatorCategory, "<=>"], [OperatorCategory, "<->"], [OperatorCategory, "~~~"]]);
        await GroupingAssertions.CheckAsync("SELECT token_type,word FROM sql_tokenize('''unfinished')", [["UNKNOWN", "'"], [Identifier, "unfinished"]]);
    }

    /// <summary>Rejects invalid source arguments, aliases and canceled scans.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task InvalidInputs()
    {
        foreach (var sql in new[]
        {
            "SELECT * FROM sql_tokenize()", "SELECT * FROM sql_tokenize('a','b')", "SELECT * FROM sql_tokenize(1)",
            "SELECT * FROM sql_tokenize('x') t(a)", "SELECT * FROM sql_tokenize('x') WITH ORDINALITY",
            "SELECT * FROM sql_tokenize('x') t(a,A,c)",
        })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }

        await using var invalid = new SqlTokenize(null!).GetAsyncEnumerator(CancellationToken.None);
        await Assert.That(async () => await invalid.MoveNextAsync()).Throws<ArgumentNullException>();
        using var cancellation = new CancellationTokenSource();
        await using var iterator = new SqlTokenize("a b").GetAsyncEnumerator(cancellation.Token);
        await Assert.That(await iterator.MoveNextAsync()).IsTrue();
        await cancellation.CancelAsync();
        await Assert.That(async () => await iterator.MoveNextAsync()).Throws<OperationCanceledException>();
        await using var canceled = new SqlTokenize(string.Empty).GetAsyncEnumerator(cancellation.Token);
        await Assert.That(async () => await canceled.MoveNextAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Preserves the alias limits of integral and temporal series on both join sides.</summary>
    /// <param name="source">A one-row source.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("range(1)")]
    [Arguments("generate_series(0,0)")]
    [Arguments("range(DATE '2026-01-01',DATE '2026-01-02',INTERVAL '1 day')")]
    [Arguments("generate_series(DATE '2026-01-01',DATE '2026-01-01',INTERVAL '1 day')")]
    public async Task SeriesAliasLimits(string source)
    {
        const int ordinalColumns = 2;
        foreach (var prefix in new[] { string.Empty, "range(1) CROSS JOIN " })
        {
            var single = await new Database().Current.QuerySql($"SELECT i FROM {prefix}{source} AS t(i)", CancellationToken.None).ToArrayAsync();
            await Assert.That(single.Length).IsEqualTo(1);
            await Assert.That(single[0].Count).IsEqualTo(1);
            var ordinal = await new Database().Current.QuerySql($"SELECT i,n FROM {prefix}{source} WITH ORDINALITY AS t(i,n)", CancellationToken.None).ToArrayAsync();
            await Assert.That(ordinal.Length).IsEqualTo(1);
            await Assert.That(ordinal[0].Count).IsEqualTo(ordinalColumns);
            foreach (var suffix in new[] { " AS t(i,n)", " AS t(i,n,x)", " WITH ORDINALITY AS t(i,n,x)" })
            {
                var sql = $"SELECT * FROM {prefix}{source}{suffix}";
                await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
            }
        }
    }
}
