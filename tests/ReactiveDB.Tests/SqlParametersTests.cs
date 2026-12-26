// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using TUnit.Assertions;
using TUnit.Core;

namespace ReactiveDB.Tests;

/// <summary>Checks typed parameter templates and execution isolation.</summary>
public class SqlParametersTests
{
    /// <summary>Example integral value.</summary>
    private const long Example = 7;

    /// <summary>Example quoted projection value.</summary>
    private const int Nine = 9;

    /// <summary>Two positional values.</summary>
    private const int Two = 2;

    /// <summary>Example calendar year.</summary>
    private const int Year = 2026;

    /// <summary>First stream label.</summary>
    private const string First = "first";

    /// <summary>Second stream label.</summary>
    private const string Second = "second";

    /// <summary>Scalar projection template.</summary>
    private const string QueryText = "SELECT ? AS value";

    /// <summary>Scalar result label.</summary>
    private const string ValueName = "value";

    /// <summary>A null scalar argument array.</summary>
    private static readonly object?[] NullValues = [null];

    /// <summary>A mutable binary argument that must be rejected.</summary>
    private static readonly byte[] MutableBytes = [1];

    /// <summary>Checks values never enter SQL text and retain types.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task TypedValuesAndWrites()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE data (id INTEGER PRIMARY KEY, name VARCHAR)", default);
        var insert = SqlParameters.Prepare("INSERT INTO data VALUES ($1, $2)");
        const string attack = "a'); DELETE FROM data; --";
        await Assert.That(await insert.Bind(1, attack).ExecuteAsync(db)).IsEqualTo(1L);
        var rows = await SqlParameters.Prepare("SELECT name FROM data WHERE id = ?").Bind(1).Query(db.Current).ToArrayAsync();
        await Assert.That(rows[0]["name"]).IsEqualTo(attack);
        var update = SqlParameters.Prepare("UPDATE data SET name = $name WHERE id = $id");
        await Assert.That(await update.BindNamed(new Dictionary<string, object?> { ["name"] = "safe", ["id"] = 1 }).ExecuteAsync(db)).IsEqualTo(1L);
        await Assert.That(await SqlParameters.Prepare("DELETE FROM data WHERE id = ?").Bind(1).ExecuteAsync(db)).IsEqualTo(1L);
        var typed = await SqlParameters.Prepare("SELECT $2 AS first, $1 AS second, $2 AS repeated").Bind(Example, "text").Query(db.Current).ToArrayAsync();
        await Assert.That(typed[0][First]).IsEqualTo("text");
        await Assert.That(typed[0][Second]).IsEqualTo(Example);
    }

    /// <summary>Checks separate lazy and concurrent bindings.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task IsolatedReusableBindings()
    {
        var db = new Database();
        var template = SqlParameters.Prepare(QueryText);
        var first = template.Bind("one");
        var second = template.Bind("two");
        var streams = await Task.WhenAll(first.Query(db.Current).ToArrayAsync().AsTask(), second.Query(db.Current).ToArrayAsync().AsTask());
        await Assert.That(streams[0][0][ValueName]).IsEqualTo("one");
        await Assert.That(streams[1][0][ValueName]).IsEqualTo("two");
        _ = await db.WriteAsync(
            async (tx, ct) =>
            {
                var rows = await first.Query(tx, ct).ToArrayAsync(ct);
                await Assert.That(rows[0][ValueName]).IsEqualTo("one");
            },
            default);
        await Assert.That(() => db.Current.QuerySql("SELECT $1 AS value", default)).Throws<FormatException>();
        var supplied = new object?[] { "original" };
        var bound = template.Bind(supplied);
        supplied[0] = "changed";
        await Assert.That((await bound.Query(db.Current).ToArrayAsync())[0][ValueName]).IsEqualTo("original");
        using var queryCancellation = new CancellationTokenSource();
        using var enumerationCancellation = new CancellationTokenSource();
        var cancellable = await first.Query(db.Current, queryCancellation.Token).ToArrayAsync(enumerationCancellation.Token);
        await Assert.That(cancellable[0][ValueName]).IsEqualTo("one");
    }

    /// <summary>Checks quotes, escaped quotes and nested comments.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task LexicalBoundaries()
    {
        var db = new Database();
        var rows = await SqlParameters.Prepare("/* $missing /* ? */ */ SELECT '?' AS literal, 'it''s $name' AS text, ? AS value -- ?\n").Bind(Nine).Query(db.Current).ToArrayAsync();
        await Assert.That(rows[0]["literal"]).IsEqualTo("?");
        await Assert.That(rows[0]["text"]).IsEqualTo("it's $name");
        await Assert.That(rows[0][ValueName]).IsEqualTo(Nine);
        await Assert.That(new SqlParameterLexer("SELECT ? AS \"$identifier\"").Read()).IsEqualTo("SELECT $1 AS \"$identifier\"");
        await Assert.That(new SqlParameterLexer("SELECT 1 AS \"a\"\"?\"").Read()).IsEqualTo("SELECT 1 AS \"a\"\"?\"");
        await Assert.That(new SqlParameterLexer("SELECT 1 -- trailing").Read()).IsEqualTo("SELECT 1  ");
        await Assert.That(new SqlParameterLexer("SELECT '?'").Read()).IsEqualTo("SELECT '?'");
        await Assert.That((await SqlParameters.Prepare("SELECT NULL AS value").Bind().Query(db.Current).ToArrayAsync())[0][ValueName]).IsNull();
        await Assert.That(await SqlParameters.Prepare("VALUES(?)").Bind(1).Query(db.Current).CountAsync()).IsEqualTo(1);
        await Assert.That((await SqlParameters.Prepare(QueryText).Bind(NullValues).Query(db.Current).ToArrayAsync())[0][ValueName]).IsNull();
    }

    /// <summary>Rejects ambiguous tokens and unsafe persistent statement templates.</summary>
    /// <param name="sql">Invalid SQL template.</param>
    /// <returns>The verification task.</returns>
    [Test]
    [Arguments("SELECT '")]
    [Arguments("SELECT /*")]
    [Arguments("VALUES(?) /*")]
    [Arguments("SELECT ?;")]
    [Arguments("SELECT ?x")]
    [Arguments("SELECT x$1")]
    [Arguments("SELECT _$1")]
    [Arguments("?")]
    [Arguments("/* comment */")]
    [Arguments("SELECT \"")]
    [Arguments("SELECT $")]
    [Arguments("SELECT $$")]
    [Arguments("SELECT $tag$")]
    [Arguments("SELECT $0")]
    [Arguments("SELECT $01")]
    [Arguments("SELECT $1x")]
    [Arguments("SELECT $9999999999999999")]
    [Arguments("SELECT $2")]
    [Arguments("SELECT ?, $1")]
    [Arguments("SELECT $a, $1")]
    [Arguments("CREATE VIEW v AS SELECT ?")]
    public async Task RejectsInvalidTemplates(string sql) =>
        await Assert.That(() => SqlParameters.Prepare(sql)).Throws<FormatException>();

    /// <summary>Rejects missing, excess, mismatched and mutable values.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task RejectsInvalidBindings()
    {
        var positional = SqlParameters.Prepare(QueryText);
        var named = SqlParameters.Prepare("SELECT $name AS value");
        var positionalError = await Assert.That(() => positional.Bind()).Throws<ArgumentException>();
        await Assert.That(positionalError!.ParamName).IsEqualTo("values");
        await Assert.That(() => positional.Bind(1, Two)).Throws<ArgumentException>();
        await Assert.That(() => named.Bind(1)).Throws<ArgumentException>();
        await Assert.That(() => positional.BindNamed(new Dictionary<string, object?>())).Throws<ArgumentException>();
        var namedError = await Assert.That(() => named.BindNamed(new Dictionary<string, object?>())).Throws<ArgumentException>();
        await Assert.That(namedError!.ParamName).IsEqualTo("values");
        await Assert.That(() => named.BindNamed(new Dictionary<string, object?> { ["other"] = 1 })).Throws<ArgumentException>();
        await Assert.That(() => positional.Bind(new object())).Throws<ArgumentException>();
        await Assert.That(() => positional.Bind(MutableBytes)).Throws<ArgumentException>();
        await Assert.That(static () => SqlParameters.Prepare(null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => SqlParameters.Prepare(" ")).Throws<ArgumentException>();
        await Assert.That(() => positional.Bind((object?[])null!)).Throws<ArgumentNullException>();
        await Assert.That(() => named.BindNamed((IReadOnlyDictionary<string, object?>)null!)).Throws<ArgumentNullException>();
        await Assert.That(() => positional.Bind(1).Query((DatabaseSnapshot)null!)).Throws<ArgumentNullException>();
        await Assert.That(() => positional.Bind(1).Query((DatabaseTransaction)null!)).Throws<ArgumentNullException>();
        await Assert.That(async () => await positional.Bind(1).ExecuteAsync(null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => BoundSqlParameters.Resolve("$1")).Throws<FormatException>();
    }

    /// <summary>Checks consumer contexts and interleaved lazy enumerators remain independent.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task InterleavedEnumeratorsAndScalarTypes()
    {
        var db = new Database();
        var template = SqlParameters.Prepare("SELECT ? AS value FROM range(2)");
        await using var first = template.Bind(First).Query(db.Current).GetAsyncEnumerator();
        await using var second = template.Bind(Second).Query(db.Current).GetAsyncEnumerator();
        await Assert.That(await first.MoveNextAsync()).IsTrue();
        await Assert.That(static () => BoundSqlParameters.Resolve("$1")).Throws<FormatException>();
        await Assert.That(await second.MoveNextAsync()).IsTrue();
        await Assert.That(first.Current[ValueName]).IsEqualTo(First);
        await Assert.That(second.Current[ValueName]).IsEqualTo(Second);
        await Assert.That(await first.MoveNextAsync()).IsTrue();
        await Assert.That(first.Current[ValueName]).IsEqualTo(First);
        var scalar = SqlParameters.Prepare("SELECT $value AS value");
        object?[] values = [true, 1, 1L, 1M, 1.0, Guid.Empty, new DateOnly(Year, 1, 1), new TimeOnly(1, 0), DateTime.UnixEpoch, new Blob([1])];
        foreach (var value in values)
        {
            var rows = await scalar.BindNamed(new Dictionary<string, object?> { [ValueName] = value }).Query(db.Current).ToArrayAsync();
            await Assert.That(rows[0][ValueName]).IsEqualTo(value);
        }

        var repeated = SqlParameters.Prepare("SELECT $value AS a, $value AS b");
        var repeatedRows = await repeated.BindNamed(new Dictionary<string, object?> { [ValueName] = 1 }).Query(db.Current).ToArrayAsync();
        await Assert.That(repeatedRows[0]["b"]).IsEqualTo(1);
    }
}
