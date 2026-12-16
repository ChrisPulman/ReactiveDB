// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nested field conversion, durable encoding and integrity.</summary>
public sealed class StructStorageTests
{
    /// <summary>Command for a named record key and nested payload.</summary>
    private const string Create = "CREATE TABLE objects (id STRUCT(k INT) PRIMARY KEY, data STRUCT (label VARCHAR, detail STRUCT(nums INTEGER[2], note VARCHAR)) NOT NULL, items STRUCT(v INT)[])";

    /// <summary>Mixed case names and reordered fields.</summary>
    private const string Insert = "INSERT INTO objects VALUES (struct_pack(K := '1'), struct_pack(detail := struct_pack(note := NULL, nums := ['1',2]), LABEL := 'text'), [struct_pack(v := 1),NULL])";

    /// <summary>Verifies values, keys and schema after replay and checkpoint.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Recovery()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "objects.dbrx");
        var token = CancellationToken.None;
        try
        {
            await using (var db = await DatabaseFile.OpenAsync(path, new(), token))
            {
                _ = await db.ExecuteSqlAsync(Create, token);
                _ = await db.ExecuteSqlAsync(Insert, token);
            }

            await using (var replay = await DatabaseFile.OpenAsync(path, new(), token))
            {
                await CheckAsync(replay);
                await replay.CheckpointAsync(token);
            }

            await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
            await CheckAsync(restored);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Checks structural equality and invalid source shapes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Values()
    {
        var token = CancellationToken.None;
        const string sql = "SELECT struct_pack(v := [1]) AS a, struct_pack(V := [1]) AS b, struct_pack(y := [1]) AS c, struct_pack(v := [2]) AS d, struct_pack(q := 1, v := 2) AS e";
        var row = await new Database().Current.QuerySql(sql, token).SingleAsync(token);
        var value = row["a"]!;
        await Assert.That(value.Equals(row["b"])).IsTrue();
        await Assert.That(value.GetHashCode()).IsEqualTo(row["b"]!.GetHashCode());
        await Assert.That(value.Equals(row["c"])).IsFalse();
        await Assert.That(value.Equals(row["d"])).IsFalse();
        await Assert.That(value.Equals(row["e"])).IsFalse();
        var comparable = (IComparable)value;
        await Assert.That(value.Equals(null)).IsFalse();
        await Assert.That(() => comparable.CompareTo("invalid")).Throws<ArgumentException>();
        const string compare = "SELECT struct_pack(v := 1) = struct_pack(V := 1), struct_pack(v := 1) < struct_pack(v := 2), "
            + "struct_pack(v := 1) < struct_pack(y := 1), struct_pack(v := 1, y := 2) > struct_pack(v := 1)";
        await GroupingAssertions.CheckAsync(compare, [[true, true, true, true]]);
        var column = new SqlColumn("s STRUCT(x INT, y INT)", [], []);
        var duplicate = new Dictionary<string, object?> { ["x"] = 1, ["X"] = 1 };
        await Assert.That(() => column.ConvertValue(duplicate)).Throws<FormatException>();
    }

    /// <summary>Rejects invalid declarations and writes atomically.</summary>
    /// <param name="sql">Statement to reject.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CREATE TABLE t (v STRUCT(a INT, A INT))")]
    [Arguments("CREATE TABLE t (v STRUCT(a INT PRIMARY KEY))")]
    [Arguments("CREATE TABLE t (v STRUCT(a INT NOT NULL))")]
    [Arguments("CREATE TABLE t (v STRUCT(a INT UNIQUE))")]
    [Arguments("CREATE TABLE t (v STRUCT(a INT DEFAULT 1))")]
    [Arguments("CREATE TABLE t (v STRUCT(a INT CHECK(a > 0)))")]
    [Arguments("CREATE TABLE t (v STRUCT(a INT REFERENCES ref(id)))")]
    [Arguments("INSERT INTO objects VALUES (1,NULL,NULL)")]
    [Arguments("INSERT INTO objects VALUES (struct_pack(a := 1),NULL,NULL)")]
    [Arguments("INSERT INTO objects VALUES (struct_pack(k := 1, x := 2),NULL,NULL)")]
    [Arguments("INSERT INTO objects VALUES (struct_packxxx(k := 1),NULL,NULL)")]
    [Arguments("INSERT INTO objects VALUES (struct_pack k, NULL,NULL)")]
    [Arguments("INSERT INTO objects VALUES (struct_pack(k = 1),NULL,NULL)")]
    [Arguments("INSERT INTO objects VALUES (struct_pack(k : 1),NULL,NULL)")]
    [Arguments("INSERT INTO objects VALUES (struct_pack(k := 1,K := 2),NULL,NULL)")]
    [Arguments("INSERT INTO objects VALUES (struct_pack(k := 1 x),NULL,NULL)")]
    public async Task Invalid(string sql)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(Create, token);
        var before = db.Current;
        await Assert.That(async () => await db.ExecuteSqlAsync(sql, token)).Throws<FormatException>();
        await Assert.That(db.Current).IsSameReferenceAs(before);
    }

    /// <summary>Expands declared fields from nullable stored and derived rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Expand()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE nested (id INT, record_value STRUCT  (x INT, child STRUCT(y INT)))", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO nested VALUES (1, NULL), (2, struct_pack(x := 1, child := struct_pack(y := 1)))", token);
        var direct = await db.Current.QuerySql("SELECT unnest(record_value, recursive := true) FROM nested ORDER BY x", token).ToArrayAsync(token);
        await Assert.That(direct[0]["x"]).IsEqualTo(1);
        await Assert.That(direct[1]["y"]).IsNull();
        const string sql = "SELECT id, unnest(record_value, recursive := true) FROM (SELECT id, record_value FROM nested) q ORDER BY id";
        var rows = await db.Current.QuerySql(sql, token).ToArrayAsync(token);
        await Assert.That(rows[0]["x"]).IsNull();
        await Assert.That(rows[0]["y"]).IsNull();
        await Assert.That(rows[1]["x"]).IsEqualTo(1);
        await Assert.That(rows[1]["y"]).IsEqualTo(1);
    }

    /// <summary>Bounds aggregate nesting.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Depth()
    {
        const int levels = 33;
        var text = $"{string.Concat(Enumerable.Repeat("STRUCT(a ", levels))}INT{new string(')', levels)}";
        await Assert.That(() => new SqlColumn($"s {text}", [], [])).Throws<FormatException>();
        var lists = string.Concat(Enumerable.Repeat("[]", levels));
        await Assert.That(() => new SqlColumn($"s STRUCT(v INT{lists})", [], [])).Throws<FormatException>();
        await Assert.That(() => new SqlColumn($"s STRUCT(v INT){lists}", [], [])).Throws<FormatException>();
    }

    /// <summary>Checks the reopened row.</summary>
    /// <param name="db">Open file.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(DatabaseFile db)
    {
        var token = CancellationToken.None;
        const string sql = "SELECT id['k'] AS k, struct_extract_at(data,1) AS label, data['detail']['nums'][1] AS n, data['detail']['note'] AS note, items[1]['v'] AS item FROM objects";
        var row = await db.Current.QuerySql(sql, token).SingleAsync(token);
        await Assert.That(row["k"]).IsEqualTo(1);
        await Assert.That(row["label"]).IsEqualTo("text");
        await Assert.That(row["n"]).IsEqualTo(1);
        await Assert.That(row["note"]).IsNull();
        await Assert.That(row["item"]).IsEqualTo(1);
        var fields = await db.Current.QuerySql("DESCRIBE objects", token).ToArrayAsync(token);
        await Assert.That(fields[1]["column_type"]).IsEqualTo("STRUCT(label VARCHAR, detail STRUCT(nums INTEGER[2], note VARCHAR))");
        await Assert.That(async () => await db.ExecuteSqlAsync(Insert, token)).Throws<InvalidOperationException>();
    }
}
