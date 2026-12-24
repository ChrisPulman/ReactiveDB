// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises delimiter scanning shared by persisted schemas and SQL fields.</summary>
public sealed class SqlDelimiterTests
{
    /// <summary>Checks two-column recovery, surrounding whitespace and empty fields.</summary>
    /// <param name="input">Text supplied to the schema splitter.</param>
    /// <param name="left">Trimmed first expression.</param>
    /// <param name="right">Trimmed second expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("id BIGINT PRIMARY KEY, payload VARCHAR", "id BIGINT PRIMARY KEY", "payload VARCHAR")]
    [Arguments("  ,  ", "", "")]
    [Arguments("a,'x,y'", "a", "'x,y'")]
    [Arguments("'a''b,c',d", "'a''b,c'", "d")]
    [Arguments("\"a\"\"b,c\",d", "\"a\"\"b,c\"", "d")]
    [Arguments(" 'a''b,c", "'a''b", "c")]
    [Arguments("'a\"b,c\",d", "'a\"b,c\"", "d")]
    [Arguments(" f([1,2],{'x':(1,2)}) ,  d ", "f([1,2],{'x':(1,2)})", "d")]
    public async Task SplitTwoFields(string input, string left, string right)
    {
        var parts = SqlGrammar.Split(input);
        string[] expected = [left, right];
        await Assert.That(parts).IsEquivalentTo(expected, TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    /// <summary>Only unquoted, top-level commas separate projections.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestedProjection()
    {
        const string projection = """coalesce(a, 'it''s,ok'), "x,""y", [1,2], {'value': (a,b)}, d""";
        string[] expected = ["coalesce(a, 'it''s,ok')", "\"x,\"\"y\"", "[1,2]", "{'value': (a,b)}", "d"];
        await Assert.That(SqlGrammar.Split(projection)).IsEquivalentTo(expected, TUnit.Assertions.Enums.CollectionOrdering.Matching);
        var single = SqlGrammar.Split("  single  ");
        var empty = SqlGrammar.Split(string.Empty);
        await Assert.That(single.Length).IsEqualTo(1);
        await Assert.That(single[0]).IsEqualTo("single");
        await Assert.That(empty.Length).IsEqualTo(1);
        await Assert.That(empty[0]).IsEqualTo(string.Empty);
    }

    /// <summary>Finds the enclosing comma or closing bracket without interpreting quoted punctuation.</summary>
    /// <param name="field">Complete field text.</param>
    /// <param name="suffix">Delimiter and remaining input.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("plain", "")]
    [Arguments("f(1,2)", ")")]
    [Arguments("[1,2]", "]")]
    [Arguments("{'k': [1,2]}", "}")]
    [Arguments("'a,)''x'", ",tail")]
    [Arguments("\"a,]\"\"x\"", ",tail")]
    [Arguments("'", "")]
    [Arguments("", ",")]
    public async Task FieldBoundary(string field, string suffix) =>
        await Assert.That(SqlGrammar.FieldLength(field + suffix, 0)).IsEqualTo(field.Length);

    /// <summary>Quoted brackets are ignored while real nesting retains the configured limit.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DepthLimit()
    {
        const string field = "['[[[',1]";
        const int maximum = SqlConstants.MaximumListDepth;
        await Assert.That(SqlGrammar.FieldLength(field, maximum - 1)).IsEqualTo(field.Length);
        await Assert.That(static () => SqlGrammar.FieldLength(field, maximum)).Throws<FormatException>();
    }

    /// <summary>Quoted and nested clause names never split the surrounding expression.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ClausesRespectQuotedAndNestedText()
    {
        const string text = "f('FROM', (SELECT x FROM y)) FROM t";
        await Assert.That(SqlGrammar.FindClause(text, "FROM")).IsEqualTo(text.LastIndexOf("FROM", StringComparison.Ordinal));
        await Assert.That(SqlGrammar.FindClause(text, "LIMIT")).IsEqualTo(-1);
        await Assert.That(SqlGrammar.IsDistinctPrefix("k IS NOT DISTINCT ")).IsTrue();
        await Assert.That(SqlGrammar.IsDistinctPrefix("SELECT DISTINCT ")).IsFalse();
        await Assert.That(SqlGrammar.IsDistinctPrefix("SELECT k ")).IsFalse();
        await Assert.That(SqlGrammar.Operators["!="](1)).IsTrue();
    }

    /// <summary>Separates the outer ordering without consuming a local ordering or a literal.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestedOrdering()
    {
        const string inner = "f(k ORDER BY x), 'ORDER BY'";
        var arguments = $"{inner} ORDER BY id DESC";
        var order = SqlGrammar.SplitOrdering(ref arguments);
        await Assert.That(order).IsEqualTo("id DESC");
        await Assert.That(arguments).IsEqualTo(inner);
        await Assert.That(SqlGrammar.SplitOrdering(ref arguments)).IsNull();
    }

    /// <summary>Rejects malformed statement boundaries and invalid numeric parameters.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GrammarErrors()
    {
        await Assert.That(static () => SqlGrammar.Parse("DROP TABLE")).Throws<FormatException>();
        await Assert.That(SqlGrammar.WindowNumber("1", 1)).IsEqualTo(1);
        await Assert.That(static () => SqlGrammar.WindowNumber("0", 1)).Throws<FormatException>();
        await Assert.That(static () => SqlGrammar.WindowNumber("bad", 1)).Throws<FormatException>();
    }
}
