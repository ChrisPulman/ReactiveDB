// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks SQL envelope join pruning against sequential spatial predicates.</summary>
public sealed class SqlSpatialJoinTests
{
    /// <summary>Spatial activation command.</summary>
    private const string LoadSpatial = "LOAD spatial";

    /// <summary>Direct join statement.</summary>
    private const string JoinStatement = "SELECT * FROM probes p JOIN surfaces s ON ST_Intersects(p.g,s.g)";

    /// <summary>Direct join predicate.</summary>
    private const string Intersection = "ST_Intersects(p.g,s.g)";

    /// <summary>Inner join mode.</summary>
    private const string Inner = "INNER";

    /// <summary>Deterministic sample seed.</summary>
    private const int Seed = 336;

    /// <summary>Seeded point count.</summary>
    private const int SampleCount = 40;

    /// <summary>Exclusive random coordinate bound.</summary>
    private const int CoordinateLimit = 12;

    /// <summary>Outer ring endpoint.</summary>
    private const int SurfaceEnd = 10;

    /// <summary>Hole lower endpoint.</summary>
    private const int HoleStart = 3;

    /// <summary>Hole upper endpoint.</summary>
    private const int HoleEnd = 7;

    /// <summary>All join preservation policies agree with nested-loop evaluation.</summary>
    /// <param name="kind">Join kind.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(Inner)]
    [Arguments("LEFT")]
    [Arguments("RIGHT")]
    [Arguments("FULL")]
    [Arguments("SEMI")]
    [Arguments("ANTI")]
    public async Task MatchesSequential(string kind)
    {
        var database = await Create();
        var projection = kind is "SEMI" or "ANTI" ? "p.id AS p" : "p.id AS p, s.id AS s";
        var prefix = $"SELECT {projection} FROM probes p {kind} JOIN surfaces s ON ST_Intersects(p.g, s.g)";
        var indexed = await database.Current.QuerySql(prefix, CancellationToken.None).ToArrayAsync();
        var sequential = await database.Current.QuerySql($"{prefix} AND true", CancellationToken.None).ToArrayAsync();
        await Assert.That(indexed.Length).IsEqualTo(sequential.Length);
        for (var position = 0; position < indexed.Length; position++)
        {
            await Assert.That(indexed[position]["p"]).IsEqualTo(sequential[position]["p"]);
            if (kind is not ("SEMI" or "ANTI"))
            {
                await Assert.That(indexed[position]["s"]).IsEqualTo(sequential[position]["s"]);
            }
        }
    }

    /// <summary>Seeded points agree with an independent rectangle-with-hole reference.</summary>
    /// <param name="function">Boundary-sensitive predicate.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("ST_Contains")]
    [Arguments("ST_Intersects")]
    public async Task MatchesIndependentReference(string function)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync(LoadSpatial, CancellationToken.None);
        _ = await database.ExecuteSqlAsync("CREATE TABLE probes(id INTEGER, g GEOMETRY)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("CREATE TABLE surfaces(id INTEGER, g GEOMETRY)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO surfaces VALUES (1, ST_GeomFromText('POLYGON ((0 0,10 0,10 10,0 10,0 0),(3 3,7 3,7 7,3 7,3 3))'))", CancellationToken.None);
        var random = new ReactiveDB.PowerLoss.SeededSequence(Seed);
        var expected = new List<int>();
        for (var id = 0; id < SampleCount; id++)
        {
            var x = random.Next(-1, CoordinateLimit);
            var y = random.Next(-1, CoordinateLimit);
            var inside = function == "ST_Contains"
                ? ReferenceContains(x, y)
                : ReferenceIntersects(x, y);
            if (inside)
            {
                expected.Add(id);
            }

            _ = await database.ExecuteSqlAsync($"INSERT INTO probes VALUES ({id}, ST_Point({x},{y}))", CancellationToken.None);
        }

        var actual = await database.Current.QuerySql($"SELECT p.id AS id FROM probes p JOIN surfaces s ON {function}(s.g,p.g) ORDER BY p.id", CancellationToken.None).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(expected.Count);
        for (var position = 0; position < actual.Length; position++)
        {
            await Assert.That(Convert.ToInt32(actual[position]["id"])).IsEqualTo(expected[position]);
        }
    }

    /// <summary>Within reverses operand ownership and still applies strict boundary rules.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task WithinRechecksBoundary()
    {
        var database = await Create();
        var rows = await database.Current.QuerySql("SELECT p.id AS id FROM probes p JOIN surfaces s ON ST_Within(p.g,s.g)", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(Convert.ToInt32(rows[0]["id"])).IsEqualTo(1);
    }

    /// <summary>Envelope misses never reach the exact predicate, while envelope false positives do.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task PrunesAndRechecks()
    {
        var statement = SqlGrammar.Parse(JoinStatement);
        var schema = new SqlJoinSchema(statement, ["g"], ["g"], [], null, null);
        var point = WktGeometry.Parse("POINT (5 5)", CancellationToken.None);
        var hole = WktGeometry.Parse("POLYGON ((0 0,10 0,10 10,0 10,0 0),(3 3,7 3,7 7,3 7,3 3))", CancellationToken.None);
        var distant = WktGeometry.Parse("POINT (20 20)", CancellationToken.None);
        object[] probes = [new Dictionary<string, object?> { ["g"] = point }];
        IReadOnlyDictionary<string, object?>[] surfaces =
        [
            new Dictionary<string, object?> { ["g"] = hole },
            new Dictionary<string, object?> { ["g"] = distant },
        ];
        var checks = 0;
        bool? Exact(SqlJoinPair pair)
        {
            checks++;
            return GeometryPredicates.Evaluate((ManagedGeometry)SqlJoinLink.Read(pair.Left, "g")!, (ManagedGeometry)pair.Right!["g"]!, false);
        }

        var execution = SqlSpatialJoin.TryBind(probes.ToAsyncEnumerable(), surfaces.ToAsyncEnumerable(), schema, Intersection, new(Exact, null, null), Inner, CancellationToken.None);
        var rows = await execution!.ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(0);
        await Assert.That(checks).IsEqualTo(1);
    }

    /// <summary>Disposing after the first result releases the streaming probe without reading ahead.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task EarlyDisposal()
    {
        var statement = SqlGrammar.Parse(JoinStatement);
        var schema = new SqlJoinSchema(statement, ["g"], ["g"], [], null, null);
        var point = WktGeometry.Parse("POINT (1 1)", CancellationToken.None);
        var cell = new Dictionary<string, object?> { ["g"] = point };
        object[] probes = [cell, cell];
        IReadOnlyDictionary<string, object?>[] surfaces = [cell];
        var execution = SqlSpatialJoin.TryBind(
            probes.ToAsyncEnumerable(),
            surfaces.ToAsyncEnumerable(),
            schema,
            Intersection,
            new(static _ => true, null, null),
            Inner,
            CancellationToken.None);
        await using var iterator = execution!.GetAsyncEnumerator();
        await Assert.That(await iterator.MoveNextAsync()).IsTrue();
    }

    /// <summary>Normal exhaustion disposes the linked statement and enumeration cancellation source.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task LinkedCancellationTokens()
    {
        using var statementCancellation = new CancellationTokenSource();
        using var enumerationCancellation = new CancellationTokenSource();
        var statement = SqlGrammar.Parse(JoinStatement);
        var schema = new SqlJoinSchema(statement, ["g"], ["g"], [], null, null);
        var point = WktGeometry.Parse("POINT (1 1)", CancellationToken.None);
        var cell = new Dictionary<string, object?> { ["g"] = point };
        object[] probes = [cell];
        IReadOnlyDictionary<string, object?>[] surfaces = [cell];
        var execution = SqlSpatialJoin.TryBind(
            probes.ToAsyncEnumerable(),
            surfaces.ToAsyncEnumerable(),
            schema,
            Intersection,
            new(static _ => true, null, null),
            Inner,
            statementCancellation.Token);
        await using var iterator = execution!.GetAsyncEnumerator(enumerationCancellation.Token);
        await Assert.That(await iterator.MoveNextAsync()).IsTrue();
        await Assert.That(await iterator.MoveNextAsync()).IsFalse();
    }

    /// <summary>Dependent and same-side predicates retain general join execution.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task IneligibleBindings()
    {
        var statement = SqlGrammar.Parse(JoinStatement);
        var schema = new SqlJoinSchema(statement, ["g"], ["g"], [], null, null);
        var left = Array.Empty<object>().ToAsyncEnumerable();
        var right = Array.Empty<IReadOnlyDictionary<string, object?>>().ToAsyncEnumerable();
        var test = new SqlJoinTest(static _ => true, null, null);
        await Assert.That((object?)SqlSpatialJoin.TryBind(left, right, schema, "true", test, Inner, CancellationToken.None)).IsNull();
        await Assert.That((object?)SqlSpatialJoin.TryBind(left, right, schema, "ST_Intersects(p.g,p.g)", test, Inner, CancellationToken.None)).IsNull();
        test = test with { Left = static (_, _) => ValueTask.CompletedTask };
        await Assert.That((object?)SqlSpatialJoin.TryBind(left, right, schema, Intersection, test, Inner, CancellationToken.None)).IsNull();
        test = test with { Left = null, Prepare = static (_, _) => ValueTask.CompletedTask };
        await Assert.That((object?)SqlSpatialJoin.TryBind(left, right, schema, Intersection, test, Inner, CancellationToken.None)).IsNull();
    }

    /// <summary>Pruning retains exact type diagnostics for either input.</summary>
    /// <param name="invalidLeft">Whether the invalid operand is the probe.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task InvalidOperands(bool invalidLeft)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync(LoadSpatial, CancellationToken.None);
        _ = await database.ExecuteSqlAsync("CREATE TABLE probes(g VARCHAR)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("CREATE TABLE surfaces(g GEOMETRY)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO probes VALUES ('bad')", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO surfaces VALUES (ST_Point(1,1))", CancellationToken.None);
        var from = invalidLeft ? "probes p JOIN surfaces s" : "surfaces s JOIN probes p";
        await Assert.That(async () => await database.Current.QuerySql($"SELECT * FROM {from} ON ST_Intersects(p.g,s.g)", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Tests strict rectangular surface membership without geometry code.</summary>
    /// <param name="x">Point horizontal coordinate.</param>
    /// <param name="y">Point vertical coordinate.</param>
    /// <returns>Whether the point lies in the surface interior.</returns>
    private static bool ReferenceContains(int x, int y) =>
        x is > 0 and < SurfaceEnd && y is > 0 and < SurfaceEnd
        && !(x is >= HoleStart and <= HoleEnd && y is >= HoleStart and <= HoleEnd);

    /// <summary>Tests closed rectangular surface membership without geometry code.</summary>
    /// <param name="x">Point horizontal coordinate.</param>
    /// <param name="y">Point vertical coordinate.</param>
    /// <returns>Whether the point belongs to the surface or its boundary.</returns>
    private static bool ReferenceIntersects(int x, int y) =>
        x is >= 0 and <= SurfaceEnd && y is >= 0 and <= SurfaceEnd
        && !(x is > HoleStart and < HoleEnd && y is > HoleStart and < HoleEnd);

    /// <summary>Builds hole, boundary, duplicate, empty and null cases.</summary>
    /// <returns>Loaded spatial database.</returns>
    private static async Task<Database> Create()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync(LoadSpatial, CancellationToken.None);
        _ = await database.ExecuteSqlAsync("CREATE TABLE probes(id INTEGER, g GEOMETRY)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("CREATE TABLE surfaces(id INTEGER, g GEOMETRY)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            """
            INSERT INTO probes VALUES (1, ST_Point(1,1)), (2, ST_Point(5,5)), (3, ST_Point(0,5)),
            (4, NULL), (5, ST_GeomFromText('POINT EMPTY'))
            """,
            CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            """
            INSERT INTO surfaces VALUES
            (1, ST_GeomFromText('POLYGON ((0 0,10 0,10 10,0 10,0 0),(3 3,7 3,7 7,3 7,3 3))')),
            (2, ST_GeomFromText('POLYGON ((20 20,30 20,30 30,20 30,20 20))')),
            (3, NULL), (4, ST_GeomFromText('POLYGON EMPTY'))
            """,
            CancellationToken.None);
        return database;
    }
}
