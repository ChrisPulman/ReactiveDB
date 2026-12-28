// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks that adjacent floating values stay different in every relational operation.</summary>
public sealed class DoubleIdentityTests
{
    /// <summary>Table for numbered values.</summary>
    private const string Table = "CREATE TABLE d (id INTEGER, v DOUBLE)";

    /// <summary>Number of rows with the value 0.3.</summary>
    private const long Repeated = 2L;

    /// <summary>Values that differ from the sum of 0.1 and 0.2 by one bit.</summary>
    private const string Neighbors = "INSERT INTO d VALUES (1, 0.3), (2, 0.1::DOUBLE + 0.2::DOUBLE), (3, 0.3), (4, 0.29999999999999993::DOUBLE), (5, NULL)";

    /// <summary>Each statement separates 0.3 from the neighboring sum.</summary>
    /// <param name="sql">Query over the neighbors.</param>
    /// <param name="expected">Exact rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT id FROM d WHERE v = 0.3 ORDER BY id", "1|3")]
    [Arguments("SELECT id FROM d WHERE v = 0.3::DOUBLE ORDER BY id", "1|3")]
    [Arguments("SELECT id FROM d WHERE v <> 0.3 ORDER BY id", "2|4")]
    [Arguments("SELECT id FROM d WHERE v > 0.3 ORDER BY id", "2")]
    [Arguments("SELECT id FROM d WHERE v < 0.3 ORDER BY id", "4")]
    [Arguments("SELECT id FROM d WHERE v >= 0.3 ORDER BY id", "1|2|3")]
    [Arguments("SELECT id FROM d WHERE v BETWEEN 0.3 AND 0.3 ORDER BY id", "1|3")]
    [Arguments("SELECT id FROM d WHERE v IN (0.3, 7) ORDER BY id", "1|3")]
    [Arguments("SELECT id FROM d WHERE v NOT IN (0.3, 7) ORDER BY id", "2|4")]
    [Arguments("SELECT id FROM d WHERE v IS NOT DISTINCT FROM 0.3 ORDER BY id", "1|3")]
    [Arguments("SELECT id FROM d WHERE v = 0.30000000000000004 ORDER BY id", "2")]
    [Arguments("SELECT id FROM d WHERE v + 0 = 0.3 ORDER BY id", "1|3")]
    [Arguments("SELECT id FROM d WHERE CASE v WHEN 0.3 THEN true ELSE false END ORDER BY id", "1|3")]
    [Arguments("SELECT count(*) FROM (SELECT DISTINCT v FROM d) q", "4")]
    [Arguments("SELECT v, count(*) FROM d GROUP BY v ORDER BY v NULLS LAST", "0.29999999999999993,1|0.3,2|0.30000000000000004,1|NULL,1")]
    [Arguments("SELECT v, id % 1 AS z, count(*) FROM d GROUP BY v, z ORDER BY v NULLS FIRST", "NULL,0,1|0.29999999999999993,0,1|0.3,0,2|0.30000000000000004,0,1")]
    [Arguments("SELECT count(DISTINCT v) FROM d", "3")]
    [Arguments("SELECT a.id, b.id AS o FROM d a JOIN d b ON a.v = b.v ORDER BY a.id, b.id", "1,1|1,3|2,2|3,1|3,3|4,4")]
    [Arguments("SELECT id FROM d WHERE v IN (SELECT v FROM d WHERE id = 1) ORDER BY id", "1|3")]
    [Arguments("SELECT max(v), min(v) FROM d", "0.30000000000000004,0.29999999999999993")]
    [Arguments("SELECT v FROM d WHERE id < 5 INTERSECT SELECT 0.3::DOUBLE", "0.3")]
    [Arguments("SELECT v FROM d WHERE id = 2 EXCEPT SELECT 0.3::DOUBLE", "0.30000000000000004")]
    [Arguments("SELECT id FROM d ORDER BY v DESC NULLS LAST, id", "2|1|3|4|5")]
    [Arguments("SELECT sum(v) FROM d WHERE id < 4", "0.90000000000000004")]
    [Arguments("SELECT nullif(v, 0.3) FROM d WHERE id < 4 ORDER BY id", "NULL|0.30000000000000004|NULL")]
    [Arguments("SELECT id, count(*) OVER (ORDER BY v RANGE BETWEEN 0 PRECEDING AND CURRENT ROW) AS n FROM d WHERE id < 5 ORDER BY id", "1,2|2,1|3,2|4,1")]
    [Arguments("SELECT id, rank() OVER (ORDER BY v) AS r FROM d WHERE id < 5 ORDER BY id", "1,2|2,4|3,2|4,1")]
    public async Task NeighborsAreDifferentValues(string sql, string expected)
    {
        var database = await QueryAnswers.CreateAsync(Table, Neighbors);
        await Assert.That(await QueryAnswers.ReadAsync(database, sql)).IsEqualTo(expected);
        foreach (var index in new[] { "CREATE INDEX lookup ON d (v)", "ANALYZE d" })
        {
            _ = await database.ExecuteSqlAsync(index, CancellationToken.None);
            await Assert.That(await QueryAnswers.ReadAsync(database, sql)).IsEqualTo(expected).Because(index);
        }
    }

    /// <summary>A deletion removes only the named value.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DeletionKeepsTheNeighbor()
    {
        var database = await QueryAnswers.CreateAsync(Table, Neighbors);
        await Assert.That(await database.ExecuteSqlAsync("DELETE FROM d WHERE v = 0.3", CancellationToken.None)).IsEqualTo(Repeated);
        await Assert.That(await QueryAnswers.ReadAsync(database, "SELECT id FROM d ORDER BY id")).IsEqualTo("2|4|5");
    }

    /// <summary>A written DOUBLE is stored as the nearest value, so that its own literal finds and deletes it, and no other row.</summary>
    /// <param name="seed">Random seed.</param>
    /// <param name="minimum">Lowest binary exponent.</param>
    /// <param name="maximum">Highest binary exponent.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(8, -30, 0)]
    [Arguments(9, 0, 50)]
    public async Task LiteralsFindTheirOwnValue(int seed, int minimum, int maximum)
    {
        const int groups = 40;
        double[] values = [.. Count(RealNumberReference.Adjacent(seed, groups, minimum, maximum)).Keys];
        var literals = Array.ConvertAll(values, static value => RealNumberReference.Literal(RealNumberReference.Exact(value)));
        var rows = string.Join(", ", Array.ConvertAll(literals, literal => string.Create(CultureInfo.InvariantCulture, $"({Array.IndexOf(literals, literal)}, {literal}, {literal})")));
        var database = await QueryAnswers.CreateAsync("CREATE TABLE d (id INTEGER, v DOUBLE, k DECIMAL(38,22))", $"INSERT INTO d VALUES {rows}", "CREATE INDEX lookup ON d (v)");
        var stored = await database.Current.QuerySql("SELECT v, k::DOUBLE AS c, k + 0::DOUBLE AS s FROM d ORDER BY id", CancellationToken.None).ToArrayAsync();
        for (var index = 0; index < values.Length; index++)
        {
            await Assert.That(stored[index]["v"]).IsEqualTo(values[index]).Because(literals[index]);
            await Assert.That(stored[index]["c"]).IsEqualTo(SqlWideMath.ToDouble(stored[index]["s"])).Because(literals[index]);
            await Assert.That(await QueryAnswers.ReadAsync(database, $"SELECT id FROM d WHERE v = {literals[index]}")).IsEqualTo(index.ToString(CultureInfo.InvariantCulture)).Because(literals[index]);
            await Assert.That(await database.ExecuteSqlAsync($"DELETE FROM d WHERE v = {literals[index]}", CancellationToken.None)).IsEqualTo(1L).Because(literals[index]);
        }
    }

    /// <summary>Different powers of two and their neighbors have different value hashes and sort keys.</summary>
    /// <param name="exponent">Binary exponent whose runtime text is wrong in .NET 10.0.13.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(-25)]
    [Arguments(-958)]
    public async Task PowersOfTwoHaveTheirOwnKeys(int exponent)
    {
        var value = Math.ScaleB(1, exponent);
        double[] values = [Math.BitDecrement(value), value, Math.BitIncrement(value)];
        var rows = string.Join(", ", Array.ConvertAll(values, static real => $"(CAST('{real.ToString("E16", CultureInfo.InvariantCulture)}' AS DOUBLE))"));
        var database = await QueryAnswers.CreateAsync("CREATE TABLE d (v DOUBLE)", $"INSERT INTO d VALUES {rows}");
        await Assert.That(await QueryAnswers.ReadAsync(database, "SELECT count(DISTINCT v), count(DISTINCT hash(v)), count(DISTINCT create_sort_key(v, 'ASC NULLS LAST')) FROM d")).IsEqualTo("3,3,3");
    }

    /// <summary>Range frames measure FLOAT and DOUBLE keys by the digits that the application wrote.</summary>
    /// <param name="type">Key type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("FLOAT")]
    [Arguments("DOUBLE")]
    public async Task RangeFramesUseWrittenDigits(string type)
    {
        var database = await QueryAnswers.CreateAsync($"CREATE TABLE r (id INTEGER, v {type})", "INSERT INTO r VALUES (1, 0.1), (2, 0.2), (3, 0.3), (4, 0.45)");
        await Assert.That(await QueryAnswers.ReadAsync(database, "SELECT id, count(*) OVER (ORDER BY v RANGE BETWEEN 0.1 PRECEDING AND CURRENT ROW) AS n FROM r ORDER BY id"))
            .IsEqualTo("1,1|2,2|3,2|4,1");
        _ = await database.ExecuteSqlAsync("INSERT INTO r VALUES (5, 'NaN')", CancellationToken.None);
        await Assert.That(async () => await QueryAnswers.ReadAsync(database, "SELECT count(*) OVER (ORDER BY v RANGE BETWEEN 0.1 PRECEDING AND CURRENT ROW) AS n FROM r")).Throws<OverflowException>();
    }

    /// <summary>Keys accept neighbors and reject the same value.</summary>
    /// <param name="constraint">Key constraint.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("PRIMARY KEY")]
    [Arguments("UNIQUE")]
    public async Task KeysAcceptNeighbors(string constraint)
    {
        var database = await QueryAnswers.CreateAsync($"CREATE TABLE d (v DOUBLE {constraint})", "INSERT INTO d VALUES (0.3), (0.1::DOUBLE + 0.2::DOUBLE), (0.0)");
        await Assert.That(await QueryAnswers.ReadAsync(database, "SELECT count(*) FROM d")).IsEqualTo("3");
        await Assert.That(async () => await database.ExecuteSqlAsync("INSERT INTO d VALUES (0.3)", CancellationToken.None)).Throws<Exception>();
        await Assert.That(async () => await database.ExecuteSqlAsync("INSERT INTO d VALUES (-0.0::DOUBLE)", CancellationToken.None)).Throws<Exception>();
    }

    /// <summary>FLOAT, exact numbers and special values compare by their exact number.</summary>
    /// <param name="expression">Boolean expressions.</param>
    /// <param name="expected">Exact answers.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("0.1::FLOAT = 0.1, 0.1 = 0.1::FLOAT, 0.1::FLOAT = 0.1::DOUBLE, 0.1::FLOAT > 0.1::DOUBLE", "True,True,False,True")]
    [Arguments("0.1::FLOAT = 0.1::DECIMAL(2,1), 0.5::FLOAT = 0.5::DECIMAL(2,1)", "False,True")]
    [Arguments("0.1::DOUBLE = 0.1::DECIMAL(2,1), 0.1::DOUBLE < 0.1000000000000000000000000001::DECIMAL(38,28)", "True,True")]
    [Arguments("9007199254740992::DOUBLE = 9007199254740993::BIGINT, 9007199254740992::DOUBLE < 9007199254740993::BIGINT", "False,True")]
    [Arguments("9223372036854775807::BIGINT < 9223372036854775807::DOUBLE, 18446744073709551615::UBIGINT = 18446744073709551616::DOUBLE", "True,False")]
    [Arguments("1e23::DOUBLE = 99999999999999991611392::HUGEINT, 1e23::DOUBLE = 100000000000000000000000::HUGEINT", "True,False")]
    [Arguments("'NaN'::DOUBLE = 'NaN'::DOUBLE, 'NaN'::DOUBLE > 'Infinity'::DOUBLE, 'NaN'::DOUBLE > 1::HUGEINT, 'NaN'::FLOAT = 'NaN'::DOUBLE", "True,True,True,True")]
    [Arguments("CAST(0.3::DOUBLE AS DECIMAL(38,20)), CAST(0.1::FLOAT AS DECIMAL(38,20))", "0.30000000000000000000,0.10000000000000000000")]
    [Arguments("CAST(0.1::DOUBLE + 0.2::DOUBLE AS DECIMAL(38,20)), CAST(0.1::DOUBLE + 0.2::DOUBLE AS DECIMAL(18,17)) = 0.3", "0.30000000000000004000,False")]
    [Arguments("0.0::DOUBLE = -0.0::DOUBLE, -0.0::DOUBLE = 0, -0.0::DOUBLE < 0.0::DOUBLE", "True,True,False")]
    [Arguments("'Infinity'::DOUBLE > 1e308::DOUBLE, '-Infinity'::DOUBLE < -99999999999999999999999999999999999999::DECIMAL(38,0)", "True,True")]
    public async Task TypesShareOneNumberLine(string expression, string expected) =>
        await Assert.That(await QueryAnswers.ReadAsync($"SELECT {expression}")).IsEqualTo(expected);

    /// <summary>Special values form one group each and join with themselves.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SpecialValuesAreKeys()
    {
        var database = await QueryAnswers.CreateAsync(
            "CREATE TABLE d (id INTEGER, v DOUBLE, f FLOAT)",
            "INSERT INTO d SELECT i, v, v AS f FROM (VALUES (1, 'NaN'::DOUBLE), (2, 'NaN'::DOUBLE), (3, 0.0::DOUBLE), (4, -0.0::DOUBLE), (5, 'Infinity'::DOUBLE), (6, '-Infinity'::DOUBLE)) t(i, v)");
        foreach (var column in new[] { "v", "f" })
        {
            await Assert.That(await QueryAnswers.ReadAsync(database, $"SELECT min(id) AS i, count(*) AS n FROM d GROUP BY {column} ORDER BY i")).IsEqualTo("1,2|3,2|5,1|6,1");
            await Assert.That(await QueryAnswers.ReadAsync(database, $"SELECT count(*) FROM d a JOIN d b ON a.{column} = b.{column}")).IsEqualTo("10");
            await Assert.That(await QueryAnswers.ReadAsync(database, $"SELECT id FROM d WHERE {column} = 'NaN'::DOUBLE ORDER BY id")).IsEqualTo("1|2");
            await Assert.That(await QueryAnswers.ReadAsync(database, $"SELECT id FROM d WHERE {column} = 0 ORDER BY id")).IsEqualTo("3|4");
        }
    }

    /// <summary>Joins between different number types match exact numbers only.</summary>
    /// <param name="type">Type of the exact side.</param>
    /// <param name="value">Value of the exact side.</param>
    /// <param name="expected">Matching rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("DECIMAL(18,17)", "0.3", "1")]
    [Arguments("DECIMAL(18,17)", "0.30000000000000004", "2")]
    [Arguments("BIGINT", "9007199254740992", "3")]
    [Arguments("BIGINT", "9007199254740993", "")]
    [Arguments("HUGEINT", "9007199254740994", "4")]
    [Arguments("DECIMAL(38,0)", "99999999999999991611392", "5")]
    public async Task MixedJoinsMatchExactNumbers(string type, string value, string expected)
    {
        var database = await QueryAnswers.CreateAsync(
            Table,
            "INSERT INTO d VALUES (1, 0.3), (2, 0.1::DOUBLE + 0.2::DOUBLE), (3, 9007199254740992::DOUBLE), (4, 9007199254740994::DOUBLE), (5, 1e23)",
            $"CREATE TABLE e (k {type})",
            $"INSERT INTO e VALUES ({value})");
        await Assert.That(await QueryAnswers.ReadAsync(database, "SELECT id FROM d JOIN e ON d.v = e.k")).IsEqualTo(expected);
        await Assert.That(await QueryAnswers.ReadAsync(database, "SELECT id FROM e JOIN d ON d.v = e.k")).IsEqualTo(expected);
        await Assert.That(await QueryAnswers.ReadAsync(database, "SELECT id FROM d WHERE v IN (SELECT k FROM e)")).IsEqualTo(expected);
        await Assert.That(await QueryAnswers.ReadAsync(database, $"SELECT id FROM d WHERE v = CAST({value} AS {type})")).IsEqualTo(expected);
    }

    /// <summary>Random adjacent values give the same groups, joins, filters and extrema as their bits.</summary>
    /// <param name="seed">Random seed.</param>
    /// <param name="minimum">Lowest binary exponent.</param>
    /// <param name="maximum">Highest binary exponent.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1, -1074, 1023)]
    [Arguments(2, -100, 100)]
    [Arguments(3, -12, 12)]
    [Arguments(4, 50, 70)]
    public async Task RandomNeighborsMatchTheirBits(int seed, int minimum, int maximum)
    {
        const int groups = 60;
        var values = RealNumberReference.Adjacent(seed, groups, minimum, maximum);
        var database = await QueryAnswers.CreateAsync(Table, Insert("d", [.. values, .. values]));
        var counts = Count(values);
        var grouped = await database.Current.QuerySql("SELECT v, count(*) AS n FROM d GROUP BY v", CancellationToken.None).ToArrayAsync();
        await Assert.That(grouped.Length).IsEqualTo(counts.Count);
        foreach (var row in grouped)
        {
            await Assert.That(row["n"]).IsEqualTo(counts[(double)row["v"]!]);
        }

        var pairs = 0L;
        var ordered = new List<string>();
        foreach (var (value, count) in counts)
        {
            pairs += count * count;
            ordered.Add(RealNumberReference.Text(value));
        }

        await Assert.That(await QueryAnswers.ReadAsync(database, "SELECT count(*) FROM d a JOIN d b ON a.v = b.v")).IsEqualTo(pairs.ToString(CultureInfo.InvariantCulture));
        await Assert.That(await QueryAnswers.ReadAsync(database, "SELECT count(DISTINCT v) FROM d")).IsEqualTo(counts.Count.ToString(CultureInfo.InvariantCulture));
        await Assert.That(await QueryAnswers.ReadAsync(database, "SELECT min(v), max(v) FROM d")).IsEqualTo($"{ordered[0]},{ordered[^1]}");
        await Assert.That(await QueryAnswers.ReadAsync(database, "SELECT DISTINCT v FROM d ORDER BY v")).IsEqualTo(string.Join('|', ordered));
        const int step = 7;
        for (var index = 0; index < values.Length; index += step)
        {
            var lower = 0L;
            foreach (var (value, count) in counts)
            {
                lower += value < values[index] ? count : 0;
            }

            var expected = $"{counts[values[index]]},{lower}";
            var constant = $"CAST('{RealNumberReference.Text(values[index])}' AS DOUBLE)";
            await Assert.That(await QueryAnswers.ReadAsync(database, $"SELECT count(*) FILTER (WHERE v = {constant}), count(*) FILTER (WHERE v < {constant}) FROM d")).IsEqualTo(expected);
            await Assert.That(await QueryAnswers.ReadAsync(database, $"SELECT count(*) FROM d WHERE v IN ({constant}, NULL)")).IsEqualTo(expected[..expected.IndexOf(',')]);
        }
    }

    /// <summary>Filters with exact literals next to stored values agree with unbounded arithmetic.</summary>
    /// <param name="seed">Random seed.</param>
    /// <param name="minimum">Lowest binary exponent.</param>
    /// <param name="maximum">Highest binary exponent.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(5, -12, 12)]
    [Arguments(6, 45, 62)]
    [Arguments(7, 62, 110)]
    public async Task ExactLiteralsMatchUnboundedArithmetic(int seed, int minimum, int maximum)
    {
        const int groups = 40;
        const int step = 3;
        var values = RealNumberReference.Adjacent(seed, groups, minimum, maximum);
        var database = await QueryAnswers.CreateAsync(Table, Insert("d", values));
        for (var index = 0; index < values.Length; index += step)
        {
            var exact = RealNumberReference.Exact(values[index]);
            var number = (exact.Coefficient + (index % step) - 1, exact.Exponent);
            var literal = RealNumberReference.Literal(number);
            var lower = 0;
            var equal = 0;
            foreach (var value in values)
            {
                var order = RealNumberReference.Compare(RealNumberReference.Exact(value), number);
                lower += order < 0 ? 1 : 0;
                equal += order == 0 ? 1 : 0;
            }

            foreach (var (operation, matches) in new[] { ("=", equal), ("<", lower), (">=", values.Length - lower) })
            {
                var expected = matches.ToString(CultureInfo.InvariantCulture);
                await Assert.That(await QueryAnswers.ReadAsync(database, $"SELECT count(*) FROM d WHERE v {operation} {literal}")).IsEqualTo(expected).Because($"{operation} {literal}");
                await Assert.That(await QueryAnswers.ReadAsync(database, $"SELECT count(*) FROM d WHERE v + 0 {operation} {literal}")).IsEqualTo(expected).Because($"{operation} {literal}");
            }
        }
    }

    /// <summary>Keys and indexes of a file from an earlier version are rebuilt with exact values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EarlierFileGivesExactRows()
    {
        using var root = new TransferRoot();
        var path = root.Combine("double-keys.dbrx");
        File.Copy(LegacyFixtureTests.Fixture("double-keys.dbrx"), path);
        var journal = Directory.CreateDirectory($"{path}.wal");
        File.Copy(LegacyFixtureTests.Fixture("double-keys.wal"), Path.Combine(journal.FullName, "00000000000000000006.wal"));
        for (var pass = 0; pass < Repeated; pass++)
        {
            await using var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            await Assert.That(await QueryAnswers.ReadAsync(database, "SELECT id FROM samples WHERE v = 0.3 ORDER BY id")).IsEqualTo("1|3");
            await Assert.That(await QueryAnswers.ReadAsync(database, "SELECT id FROM samples WHERE v = 0.30000000000000004 ORDER BY id")).IsEqualTo("2|4");
            await Assert.That(await QueryAnswers.ReadAsync(database, "SELECT v, count(*) AS n FROM samples GROUP BY v ORDER BY v")).IsEqualTo("0.3,2|0.30000000000000004,2|9007199254740992,2");
            await Assert.That(await QueryAnswers.ReadAsync(database, "SELECT r.label, s.id FROM readings r JOIN samples s ON r.v = s.v ORDER BY s.id")).IsEqualTo("literal,1|literal,3");
            await Assert.That(await QueryAnswers.ReadAsync(database, "SELECT label FROM readings WHERE v = 0.1::DOUBLE + 0.2::DOUBLE")).IsEqualTo(string.Empty);
            await Assert.That(await QueryAnswers.ReadAsync(database, "SELECT label FROM readings WHERE v = 'NaN'::DOUBLE OR v = 0 ORDER BY label")).IsEqualTo("nan|zero");
            await Assert.That(async () => await database.ExecuteSqlAsync("INSERT INTO readings VALUES (0.3, 'again')", CancellationToken.None)).Throws<Exception>();
            await database.CheckpointAsync(CancellationToken.None);
        }

        await using var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
        await Assert.That(await reopened.ExecuteSqlAsync("INSERT INTO readings VALUES (0.1::DOUBLE + 0.2::DOUBLE, 'sum')", CancellationToken.None)).IsEqualTo(1L);
        await Assert.That(await reopened.ExecuteSqlAsync("DELETE FROM samples WHERE v = 0.3", CancellationToken.None)).IsEqualTo(Repeated);
        await Assert.That(await QueryAnswers.ReadAsync(reopened, "SELECT id FROM samples ORDER BY id")).IsEqualTo("2|4|5|6");
    }

    /// <summary>Counts equal values in a table that holds each input twice.</summary>
    /// <param name="values">Inputs.</param>
    /// <returns>Rows for each value in ascending order.</returns>
    private static SortedDictionary<double, long> Count(double[] values)
    {
        var counts = new SortedDictionary<double, long>();
        foreach (var value in values)
        {
            counts[value] = counts.GetValueOrDefault(value) + Repeated;
        }

        return counts;
    }

    /// <summary>Writes numbered rows.</summary>
    /// <param name="table">Destination.</param>
    /// <param name="values">Stored values.</param>
    /// <returns>Insert statement.</returns>
    private static string Insert(string table, double[] values)
    {
        var text = new StringBuilder($"INSERT INTO {table} VALUES ");
        for (var index = 0; index < values.Length; index++)
        {
            _ = text.Append(index == 0 ? string.Empty : ", ").Append(CultureInfo.InvariantCulture, $"({index}, CAST('{RealNumberReference.Text(values[index])}' AS DOUBLE))");
        }

        return text.ToString();
    }
}
