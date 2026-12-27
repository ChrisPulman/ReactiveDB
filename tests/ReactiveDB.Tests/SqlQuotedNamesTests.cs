// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the reversible words that stand for quoted names.</summary>
public sealed class SqlQuotedNamesTests
{
    /// <summary>An encoded name with one space.</summary>
    private const string Spaced = "_\u02BAa\u02BA0020b";

    /// <summary>Second value of a projected row.</summary>
    private const string Second = "second";

    /// <summary>Each name returns unchanged and its word has only word characters.</summary>
    /// <param name="name">Written name.</param>
    /// <param name="plain">Whether the name is its own word.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("name", true)]
    [Arguments("_x1", true)]
    [Arguments("Größe", true)]
    [Arguments("select", false)]
    [Arguments("Order", false)]
    [Arguments("a b", false)]
    [Arguments("a.b", false)]
    [Arguments("1st", false)]
    [Arguments("a\"b", false)]
    [Arguments("a;b", false)]
    [Arguments("a\u02BAb", false)]
    [Arguments("😀", false)]
    [Arguments(" ", false)]
    public async Task RoundTrips(string name, bool plain)
    {
        var word = SqlQuotedNames.Encode(name);
        await Assert.That(word == name).IsEqualTo(plain);
        await Assert.That(SqlQuotedNames.IsEncoded(word)).IsEqualTo(!plain);
        await Assert.That(Array.TrueForAll(word.ToCharArray(), static value => value == '_' || char.IsLetterOrDigit(value))).IsTrue();
        await Assert.That(SqlQuotedNames.Decode(word)).IsEqualTo(name);
        await Assert.That(SqlQuotedNames.Lower(SqlQuotedNames.Write(word))).IsEqualTo(word);
    }

    /// <summary>Damaged words and other text stay as they are.</summary>
    /// <param name="word">Word.</param>
    /// <param name="expected">Displayed text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("_\u02BAa\u02BA00", "_\u02BAa\u02BA00")]
    [Arguments("_\u02BAa\u02BAzzzz", "_\u02BAa\u02BAzzzz")]
    [Arguments($"count({Spaced})", "count(\"a b\")")]
    [Arguments($"{Spaced} + 1", "\"a b\" + 1")]
    [Arguments("a + 1", "a + 1")]
    public async Task DecodesLabels(string word, string expected) => await Assert.That(SqlQuotedNames.Decode(word)).IsEqualTo(expected);

    /// <summary>Paths and catalog keys keep their separators.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DecodesPaths()
    {
        var key = $"s{SqlSchemaNames.Separator}{Spaced}";
        await Assert.That(SqlQuotedNames.DecodePath($"t.{Spaced}")).IsEqualTo("t.a b");
        await Assert.That(SqlQuotedNames.DecodePath($"{Spaced}.t")).IsEqualTo("a b.t");
        await Assert.That(SqlQuotedNames.DecodePath("t.a")).IsEqualTo("t.a");
        await Assert.That(SqlQuotedNames.DecodeKey(key)).IsEqualTo($"s{SqlSchemaNames.Separator}a b");
        await Assert.That(SqlQuotedNames.DecodeKey($"{Spaced}{SqlSchemaNames.Separator}t")).IsEqualTo($"a b{SqlSchemaNames.Separator}t");
        await Assert.That(SqlQuotedNames.DecodeKey("s")).IsEqualTo("s");
        await Assert.That(SqlQuotedNames.Restore($"SELECT 'x', {Spaced} FROM {key}")).IsEqualTo($"SELECT 'x', \"a b\" FROM {key}");
        await Assert.That(SqlQuotedNames.Restore($"SELECT 1 FROM {key}", schemas: true)).IsEqualTo("SELECT 1 FROM s.\"a b\"");
        await Assert.That(SqlQuotedNames.Restore($"SELECT 1 FROM s{SqlSchemaNames.Separator}t", schemas: true)).IsEqualTo("SELECT 1 FROM s.t");
        await Assert.That(SqlQuotedNames.Restore($"SELECT 's{SqlSchemaNames.Separator}t'", schemas: true)).IsEqualTo($"SELECT 's{SqlSchemaNames.Separator}t'");
        await Assert.That(SqlQuotedNames.Restore("SELECT 1")).IsEqualTo("SELECT 1");
        string[] plain = ["a"];
        await Assert.That(ReferenceEquals(SqlQuotedNames.Decode(plain), plain)).IsTrue();
        await Assert.That(string.Join(',', SqlQuotedNames.Decode(["a", Spaced]))).IsEqualTo("a,a b");
    }

    /// <summary>Only names are lowered. Text, structure labels, type fields and statements with their own names stay.</summary>
    /// <param name="sql">Statement.</param>
    /// <param name="expected">Lowered statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT 1", "SELECT 1")]
    [Arguments("\"a\"", "a")]
    [Arguments("SELECT\"a\"FROM t", "SELECT a FROM t")]
    [Arguments("SELECT \"a b\" FROM t", $"SELECT {Spaced} FROM t")]
    [Arguments("SELECT '\"a\"'", "SELECT '\"a\"'")]
    [Arguments("SELECT {\"a\": 1}", "SELECT {\"a\": 1}")]
    [Arguments("SELECT {\"a\":", "SELECT {\"a\":")]
    [Arguments("SELECT \"a\"::INTEGER", "SELECT a::INTEGER")]
    [Arguments("SELECT \"a\" COLLATE \"NOCASE\"", "SELECT a COLLATE \"NOCASE\"")]
    [Arguments("CREATE TABLE t (\"s\" STRUCT(\"a b\" INTEGER))", "CREATE TABLE t (s STRUCT(\"a b\" INTEGER))")]
    [Arguments("SELECT ROW(SELECT \"a\")", "SELECT ROW(SELECT a)")]
    [Arguments("SELECT 1 UNION (SELECT \"a\")", "SELECT 1 UNION (SELECT a)")]
    [Arguments("SELECT 1 UNION ((SELECT \"a\"))", "SELECT 1 UNION ((SELECT a))")]
    [Arguments("SELECT \"\"", "SELECT \"\"")]
    [Arguments("SELECT \"a\"\"", "SELECT \"a\"\"")]
    [Arguments("SHOW \"a\"", "SHOW \"a\"")]
    [Arguments("DESCRIBE \"a\"", "DESCRIBE \"a\"")]
    [Arguments("DESCRIBE SELECT \"a\"", "DESCRIBE SELECT a")]
    [Arguments("CREATE OR REPLACE TEMP MACRO \"m\"() AS 1", "CREATE OR REPLACE TEMP MACRO \"m\"() AS 1")]
    [Arguments("DROP TYPE \"m\"", "DROP TYPE \"m\"")]
    [Arguments("DROP TABLE \"m\"", "DROP TABLE m")]
    public async Task Lowers(string sql, string expected) => await Assert.That(SqlQuotedNames.Lower(sql)).IsEqualTo(expected);

    /// <summary>A persisted query needs the newer payload only when a relation or a qualifier is encoded.</summary>
    /// <param name="sql">Lowered query.</param>
    /// <param name="expected">Whether the newer payload is needed.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT a FROM t", false)]
    [Arguments($"SELECT a AS {Spaced} FROM t", false)]
    [Arguments($"SELECT a FROM {Spaced}", true)]
    [Arguments($"SELECT a FROM t JOIN {Spaced} ON a = b", true)]
    [Arguments($"SELECT {Spaced}.a FROM t", true)]
    [Arguments($"SELECT t.{Spaced} FROM t", true)]
    public async Task FindsEncodedRelations(string sql, bool expected) => await Assert.That(SqlQuotedNames.QualifiesEncoded(sql)).IsEqualTo(expected);

    /// <summary>Input columns are named once, and a missing map is rejected.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NamesInputs()
    {
        var columns = new Dictionary<string, int> { ["a b"] = 1, ["c"] = 0 };
        var named = SqlQuotedNames.Name<IReadOnlyDictionary<string, object?>, int>(columns, Spaced, joined: false);
        await Assert.That(string.Join(',', named.Keys)).IsEqualTo($"{Spaced},c");
        await Assert.That(ReferenceEquals(SqlQuotedNames.Name<int, int>(columns, "a", joined: false), columns)).IsTrue();
        await Assert.That(ReferenceEquals(SqlQuotedNames.Name<int, int>(columns, Spaced, joined: true), columns)).IsTrue();
        await Assert.That(ReferenceEquals(SqlQuotedNames.Name<int, int>(new Dictionary<string, int> { ["a.b"] = 1 }, Spaced, joined: false), columns)).IsFalse();
        await Assert.That(SqlQuotedNames.TryFind(columns, Spaced, out var value)).IsTrue();
        await Assert.That(value).IsEqualTo(1);
        await Assert.That(SqlQuotedNames.TryFind(columns, "c", out _)).IsTrue();
        await Assert.That(SqlQuotedNames.TryFind(columns, "d", out _)).IsFalse();
        await Assert.That(static () => SqlQuotedNames.Name<int, int>(null!, Spaced, joined: false)).Throws<ArgumentNullException>();
    }

    /// <summary>Join inputs are renamed only when a label is not an ordinary word, and equal names are rejected.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NamesJoinInputs()
    {
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { ["a b"] = Second, ["c"] = null }];
        var input = new SqlResult(["a b", "c"], rows.ToAsyncEnumerable());
        for (var pass = 0; pass <= 1; pass++)
        {
            var named = SqlQuotedNames.Name(input, Spaced, CancellationToken.None);
            await Assert.That(string.Join(',', named.Names)).IsEqualTo($"{Spaced},c");
            await Assert.That((await named.Rows.SingleAsync())[Spaced]).IsEqualTo(Second);
        }

        await Assert.That(ReferenceEquals(SqlQuotedNames.Name(input, "a", CancellationToken.None).Names, input.Names)).IsTrue();
        var plain = new SqlResult([Spaced, "c"], rows.ToAsyncEnumerable());
        await Assert.That(ReferenceEquals(SqlQuotedNames.Name(plain, Spaced, CancellationToken.None).Names, plain.Names)).IsTrue();
        var twice = SqlQuotedNames.Name(new(["a b", "A B"], rows.ToAsyncEnumerable()), Spaced, CancellationToken.None);
        await Assert.That(async () => await twice.Rows.SingleAsync()).Throws<ArgumentException>();
    }

    /// <summary>Rows without encoded names are not copied, and equal written names are rejected.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PresentsRows()
    {
        Dictionary<string, int>? labels = null;
        IReadOnlyDictionary<string, object?> plain = new Dictionary<string, object?> { ["a"] = 1 };
        await Assert.That(ReferenceEquals(SqlQuotedNames.Present(plain, ref labels), plain)).IsTrue();
        await Assert.That(ReferenceEquals(SqlQuotedNames.Present(plain, ref labels), plain)).IsTrue();
        labels = null;
        var encoded = new Dictionary<string, object?> { [Spaced] = 1 };
        await Assert.That(SqlQuotedNames.Present(encoded, ref labels)["a b"]).IsEqualTo(1);
        await Assert.That(SqlQuotedNames.Present(encoded, ref labels)["A B"]).IsEqualTo(1);
        labels = null;
        var twice = new Dictionary<string, object?> { [Spaced] = 1, ["a b"] = 1 };
        await Assert.That(() => SqlQuotedNames.Present(twice, ref labels)).Throws<FormatException>();
    }

    /// <summary>Projected rows show written names, and rows without encoded names are returned unchanged.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PresentsProjectedRows()
    {
        var plain = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["a"] = 0, ["b"] = 1 };
        var encoded = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["a"] = 0, [Spaced] = 1 };
        var twice = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["a b"] = 0, [Spaced] = 1 };
        foreach (var create in new Func<Dictionary<string, int>, IReadOnlyDictionary<string, object?>>[]
        {
            static names => new SqlNarrowRow(names, null, Second),
            static names => new SqlOutputRow(names, [null, Second]),
        })
        {
            Dictionary<string, int>? labels = null;
            var row = create(plain);
            await Assert.That(SqlQuotedNames.Present(row, ref labels)).IsSameReferenceAs(row);
            await Assert.That(SqlQuotedNames.Present(row, ref labels)).IsSameReferenceAs(row);
            labels = null;
            await Assert.That(SqlQuotedNames.Present(create(encoded), ref labels)["a b"]).IsEqualTo(Second);
            labels = null;
            await Assert.That(() => SqlQuotedNames.Present(create(twice), ref labels)).Throws<FormatException>();
        }
    }
}
