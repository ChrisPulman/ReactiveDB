// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises quoted column aliases on derived VALUES sources.</summary>
public sealed class QuotedValuesAliasTests
{
    /// <summary>The literal used to distinguish a bound column from a string.</summary>
    private const int Nine = 9;

    /// <summary>Resolves quoted names including punctuation and escaped delimiters.</summary>
    /// <param name="sql">Projection using a derived alias.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT \"IGNORE NULLS\" FROM (VALUES (9)) t(\"IGNORE NULLS\")")]
    [Arguments("SELECT \"first name\" FROM (VALUES (9)) AS t(\"first name\")")]
    [Arguments("SELECT \"a\"\"b\" FROM (VALUES (9)) t(\"a\"\"b\")")]
    [Arguments("SELECT \"a,b\" FROM (VALUES (9)) t(\"a,b\")")]
    [Arguments("SELECT \"a.b\" FROM (VALUES (9)) t(\"a.b\")")]
    [Arguments("SELECT \"(value)\" FROM (VALUES (9)) t(\"(value)\")")]
    [Arguments("SELECT ordinary FROM (VALUES (9)) t(ordinary)")]
    [Arguments("SELECT ordinary FROM (VALUES (9)) t(\"ordinary\")")]
    [Arguments("SELECT \"ordinary\" FROM (VALUES (9)) t(ordinary)")]
    [Arguments("SELECT \"FIRST NAME\" FROM (VALUES (9)) t(\"first name\")")]
    [Arguments("SELECT t.ordinary FROM (VALUES (9)) t(ordinary)")]
    [Arguments("SELECT col0 FROM (VALUES (9))")]
    [Arguments("SELECT \"__derived_0\" FROM (VALUES (9)) t(\"__derived_0\")")]
    [Arguments("SELECT \"first name\" FROM (VALUES (9)) t(\"first name\") WHERE \"first name\" > 0 LIMIT 1")]
    [Arguments("SELECT first_value(\"IGNORE NULLS\") OVER () FROM (VALUES (9)) t(\"IGNORE NULLS\")")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ResolvesNames(string sql) => GroupingAssertions.CheckAsync(sql, [[Nine]]);

    /// <summary>Preserves decoded column labels, row values and list order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WildcardUsesDecodedNames()
    {
        const string sql = "SELECT * FROM (VALUES (9,NULL,1)) t(\"a,b\", ordinary, \"a\"\"b\")";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        const int width = 3;
        await Assert.That(row.Count).IsEqualTo(width);
        await Assert.That(row["a,b"]).IsEqualTo(Nine);
        await Assert.That(row["ordinary"]).IsNull();
        await Assert.That(row["a\"b"]).IsEqualTo(1);
    }

    /// <summary>Labels direct quoted references while preserving explicit output aliases.</summary>
    /// <param name="projection">Quoted input with an optional output alias.</param>
    /// <param name="label">Expected visible column name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("\"a\"\"b\"", "a\"b")]
    [Arguments("\"a\"\"b\" AS renamed", "renamed")]
    public async Task LabelsQuotedReferences(string projection, string label)
    {
        var row = await new Database().Current.QuerySql($"SELECT {projection} FROM (VALUES (9)) t(\"a\"\"b\")", CancellationToken.None).SingleAsync();
        await Assert.That(row.Count).IsEqualTo(1);
        await Assert.That(row[label]).IsEqualTo(Nine);
    }

    /// <summary>Rejects malformed lists, decoded collisions and incorrect widths.</summary>
    /// <param name="suffix">Invalid alias declaration.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("t(\"a\",A)")]
    [Arguments("t(\"a\",\"A\")")]
    [Arguments("t(\"a,b\")")]
    [Arguments("t(a,b,c)")]
    [Arguments("t()")]
    [Arguments("t(\"\",b)")]
    [Arguments("t(\"a\",)")]
    [Arguments("t(,\"b\")")]
    [Arguments("t(\"a\" \"b\")")]
    [Arguments("t(\"unterminated,b)")]
    [Arguments("t(\"a\",b")]
    [Arguments("t(\"a\",b) trailing")]
    [Arguments("t(\"\0spatial\",b)")]
    public async Task RejectsLists(string suffix) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT * FROM (VALUES (9,1)) {suffix}", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();

    /// <summary>Protects internal binding keys and validates null helper arguments.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsInternalNames()
    {
        await Assert.That(static () => SqlIdentifier.Decode(null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => new Database().Current.QuerySql("SELECT \"\0spatial\" FROM (VALUES (9)) t(v)", CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>Leaves incomplete tokens and string literals to their existing parsers.</summary>
    /// <param name="name">Token outside a complete identifier delimiter pair.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("\"")]
    [Arguments("\"a")]
    [Arguments("a\"")]
    [Arguments("'\0'")]
    public async Task PreservesOtherTokens(string name)
    {
        await Assert.That(SqlIdentifier.Decode(name)).IsEqualTo(name);
        await Assert.That(SqlStructReader<int>.Resolve(new Dictionary<string, Func<int, object?>>(), name)).IsNull();
    }

    /// <summary>Does not interpret dots inside quoted identifiers as struct paths.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task QuotedDotIsLiteral()
    {
        var columns = new Dictionary<string, Func<int, object?>> { ["a"] = new SqlStructReader<int>(["b"], [static value => value], static value => value).Read };
        await Assert.That(SqlStructReader<int>.Resolve(columns, "\"a.b\"")).IsNull();
    }
}
