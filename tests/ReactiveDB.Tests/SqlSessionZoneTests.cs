// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks every conversion that depends on the session time zone.</summary>
public sealed class SqlSessionZoneTests
{
    /// <summary>Zone with daylight saving time west of UTC.</summary>
    private const string NewYork = "America/New_York";

    /// <summary>Zone with a half-hour offset.</summary>
    private const string Kolkata = "Asia/Kolkata";

    /// <summary>Calendar and text expressions with their text in the given session zone.</summary>
    private static readonly (string Zone, string Expression, string Expected)[] Expressions =
    [
        (NewYork, "date_part('hour', TIMESTAMPTZ '2024-01-01 02:00:00+00')", "21"),
        (NewYork, "EXTRACT(year FROM TIMESTAMPTZ '2024-01-01 02:00:00+00')", "2023"),
        (NewYork, "isodow(TIMESTAMPTZ '2024-01-01 02:00:00+00')", "7"),
        (NewYork, "dayname(TIMESTAMPTZ '2024-01-01 02:00:00+00')", "Sunday"),
        (NewYork, "monthname(TIMESTAMPTZ '2024-01-01 02:00:00+00')", "December"),
        ("UTC", "monthname(TIMESTAMPTZ '2024-01-01 02:00:00+00')", "January"),
        (NewYork, "julian(TIMESTAMPTZ '2024-01-01 05:00:00+00') = julian(TIMESTAMP '2024-01-01 00:00:00')", "true"),
        (NewYork, "date_part('timezone', TIMESTAMPTZ '2024-01-01 02:00:00+00')", "-18000"),
        (NewYork, "date_part('timezone_hour', TIMESTAMPTZ '2024-01-01 02:00:00+00')", "-5"),
        (Kolkata, "date_part('timezone_minute', TIMESTAMPTZ '2024-01-01 02:00:00+00')", "30"),
        ("UTC", "date_part('timezone', TIMESTAMPTZ '2024-01-01 02:00:00+00')", "0"),
        (NewYork, "date_trunc('day', TIMESTAMPTZ '2024-01-01 02:00:00+00')", "2023-12-31 00:00:00-05:00"),
        (NewYork, "date_trunc('day', TIMESTAMPTZ '2024-11-03 12:00:00+00')", "2024-11-03 00:00:00-04:00"),
        (NewYork, "date_trunc('minute', TIMESTAMPTZ '2024-11-03 05:30:15+00')", "2024-11-03 01:30:00-04:00"),
        (NewYork, "date_trunc('minute', TIMESTAMPTZ '2024-11-03 06:30:15+00')", "2024-11-03 01:30:00-05:00"),
        (NewYork, "TIMESTAMPTZ '2024-03-09 12:00:00' + INTERVAL 1 DAY", "2024-03-10 12:00:00-04:00"),
        (NewYork, "TIMESTAMPTZ '2024-03-09 12:00:00' + INTERVAL 24 HOUR", "2024-03-10 13:00:00-04:00"),
        (NewYork, "TIMESTAMPTZ '2024-04-10 12:00:00' - INTERVAL 1 MONTH", "2024-03-10 12:00:00-04:00"),
        (NewYork, "date_diff('day', TIMESTAMPTZ '2024-01-01 04:00:00+00', TIMESTAMPTZ '2024-01-01 06:00:00+00')", "1"),
        ("UTC", "date_diff('day', TIMESTAMPTZ '2024-01-01 04:00:00+00', TIMESTAMPTZ '2024-01-01 06:00:00+00')", "0"),
        (NewYork, "date_diff('hour', TIMESTAMPTZ '2024-11-03 05:30:00+00', TIMESTAMPTZ '2024-11-03 06:30:00+00')", "1"),
        (Kolkata, "date_diff('hour', TIMESTAMPTZ '2024-01-01 00:20:00+00', TIMESTAMPTZ '2024-01-01 00:40:00+00')", "1"),
        (NewYork, "date_sub('day', TIMESTAMPTZ '2024-03-09 12:00:00', TIMESTAMPTZ '2024-03-10 12:00:00')", "1"),
        (NewYork, "age(TIMESTAMPTZ '2024-03-10 12:00:00', TIMESTAMPTZ '2024-03-09 12:00:00') = INTERVAL 1 DAY", "true"),
        (NewYork, "time_bucket(INTERVAL 1 DAY, TIMESTAMPTZ '2024-07-01 02:00:00+00')", "2024-06-30 00:00:00-04:00"),
        (NewYork, "make_timestamptz(2024, 7, 1, 12, 0, 0)", "2024-07-01 12:00:00-04:00"),
        (NewYork, "timezone('Asia/Kolkata', TIMESTAMPTZ '2024-01-01 00:00:00+00')", "2024-01-01 05:30:00"),
        (NewYork, "strftime(TIMESTAMPTZ '2024-01-01 02:00:00+00', '%Y-%m-%d %H %z %Z')", "2023-12-31 21 -05 America/New_York"),
        (Kolkata, "strftime(TIMESTAMPTZ '2024-01-01 00:00:00+00', '%H:%M %z')", "05:30 +05:30"),
        (NewYork, "strftime(TIMESTAMP '2024-01-01 02:00:00', '%H %z|%Z')", "02 +00|"),
        ("UTC", "strftime(TIMESTAMPTZ '2024-01-01 02:00:00+00', '%H %z|%Z')", "02 +00|"),
        (NewYork, "strftime(TIMESTAMPTZ '1800-01-01 12:00:00', '%z')", "-04:56:02"),
        (NewYork, "strptime('2024-07-01 12', ['%Y-%m-%d %H %z', '%Y-%m-%d %H'])", "2024-07-01 12:00:00-04:00"),
        (NewYork, "epoch(strptime('2024-07-01 12.000000005', ['%Y-%m-%d %H.%n %z', '%Y-%m-%d %H.%n']))::BIGINT", "1719849600"),
        (NewYork, "strptime('2024-07-01 12.000000005 +00', '%Y-%m-%d %H.%n %z')", "2024-07-01 08:00:00.000000005-04:00"),
        (NewYork, "date_trunc('hour', strptime('2024-07-01 12.000000005 +00', '%Y-%m-%d %H.%n %z'))", "2024-07-01 08:00:00-04:00"),
        (NewYork, "concat('at ', TIMESTAMPTZ '2024-07-01 12:00:00+00')", "at 2024-07-01 08:00:00-04:00"),
        ("UTC", "concat('at ', TIMESTAMPTZ '2024-07-01 12:00:00+00')", "at 2024-07-01 12:00:00+00:00"),
        (NewYork, "concat('at ', TIMESTAMPTZ '10000-01-01 02:00:00+00')", "at 9999-12-31 21:00:00-05:00"),
        (NewYork, "concat('', TIMESTAMPTZ '0001-01-01 00:00:00+00')", "0001-12-31 19:03:58-04:56:02 BC"),
        (NewYork, "concat('', now()) = CAST(now() AS VARCHAR)", "true"),
        (NewYork, "concat('', NULL)", string.Empty),
    ];

    /// <summary>Casts instants, dates, clocks and text in the zone of the session.</summary>
    /// <param name="zone">Session zone.</param>
    /// <param name="expression">Scalar expression.</param>
    /// <param name="expected">Text of the result in the same session.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(NewYork, "TIMESTAMPTZ '2024-07-01 12:00:00+00'", "2024-07-01 08:00:00-04:00")]
    [Arguments(NewYork, "TIMESTAMPTZ '2024-01-01 02:00:00+00'", "2023-12-31 21:00:00-05:00")]
    [Arguments(NewYork, "TIMESTAMPTZ '2024-07-01 12:00:00'", "2024-07-01 12:00:00-04:00")]
    [Arguments(NewYork, "epoch(TIMESTAMPTZ '2024-07-01 12:00:00')::BIGINT", "1719849600")]
    [Arguments(NewYork, "date_part('epoch', TIMESTAMPTZ '2024-07-01 12:00:00')::BIGINT", "1719849600")]
    [Arguments(NewYork, "CAST(TIMESTAMPTZ '2024-01-01 02:00:00+00' AS DATE)", "2023-12-31")]
    [Arguments(NewYork, "CAST(TIMESTAMPTZ '2024-01-01 02:00:00+00' AS TIME)", "21:00:00")]
    [Arguments(NewYork, "CAST(TIMESTAMPTZ '2024-01-01 02:00:00+00' AS TIMESTAMP)", "2023-12-31 21:00:00")]
    [Arguments(NewYork, "CAST(TIMESTAMPTZ '2024-01-01 02:00:00+00' AS TIMESTAMP_NS)", "2023-12-31 21:00:00")]
    [Arguments(NewYork, "CAST(TIMESTAMP '2024-07-01 12:00:00' AS TIMESTAMPTZ)", "2024-07-01 12:00:00-04:00")]
    [Arguments(NewYork, "epoch(CAST(DATE '2024-07-01' AS TIMESTAMPTZ))::BIGINT", "1719806400")]
    [Arguments(NewYork, "epoch(CAST('2024-07-01' AS TIMESTAMPTZ))::BIGINT", "1719806400")]
    [Arguments(NewYork, "CAST(TIMESTAMP '2024-07-01 12:00:00' AS DATE)", "2024-07-01")]
    [Arguments(NewYork, "TIMESTAMPTZ '2024-03-10 02:30:00'", "2024-03-10 03:30:00-04:00")]
    [Arguments(NewYork, "TIMESTAMPTZ '2024-11-03 01:30:00'", "2024-11-03 01:30:00-05:00")]
    [Arguments(NewYork, "TIMESTAMPTZ 'infinity'", "infinity")]
    [Arguments(NewYork, "CAST(TIMESTAMPTZ '-infinity' AS DATE)", "-infinity")]
    [Arguments(NewYork, "TIMESTAMPTZ '1800-01-01 12:00:00'", "1800-01-01 12:00:00-04:56:02")]
    [Arguments(NewYork, "CAST(CAST(TIMESTAMPTZ '1800-01-01 12:00:00' AS VARCHAR) AS TIMESTAMPTZ) = TIMESTAMPTZ '1800-01-01 12:00:00'", "true")]
    [Arguments(NewYork, "TIMESTAMPTZ '12000-07-01 12:00:00+00'", "12000-07-01 08:00:00-04:00")]
    [Arguments(NewYork, "TIMESTAMPTZ '10000-01-01 02:00:00+00'", "9999-12-31 21:00:00-05:00")]
    [Arguments(NewYork, "CAST(CAST(TIMESTAMPTZ '0044-03-15 12:00:00+00 (BC)' AS VARCHAR) AS TIMESTAMPTZ) = TIMESTAMPTZ '0044-03-15 12:00:00+00 (BC)'", "true")]
    [Arguments(NewYork, "TIMESTAMPTZ '0044-03-15 12:00:00+00 (BC)'", "0044-03-15 07:03:58-04:56:02 BC")]
    [Arguments(Kolkata, "TIMESTAMPTZ '2024-01-01 00:00:00+00'", "2024-01-01 05:30:00+05:30")]
    [Arguments(Kolkata, "TIMESTAMPTZ '2024-01-01 00:00:00'::DATE", "2024-01-01")]
    [Arguments(Kolkata, "CAST(TIME '12:00:00' AS TIMETZ)", "12:00:00.000000+05:30:00")]
    [Arguments(Kolkata, "CAST(TIME '24:00:00' AS TIMETZ)", "24:00:00.000000+05:30:00")]
    [Arguments(Kolkata, "CAST('12:00:00+02' AS TIMETZ)", "12:00:00.000000+02:00:00")]
    [Arguments("utc", "TIMESTAMPTZ '2024-07-01 12:00:00'", "2024-07-01 12:00:00+00:00")]
    public async Task Conversions(string zone, string expression, string expected)
    {
        var database = await CreateAsync(zone);
        var row = await database.Current.QuerySql($"SELECT lower(CAST({expression} AS VARCHAR)) AS v FROM range(1)", CancellationToken.None).SingleAsync();
        await Assert.That(row["v"]).IsEqualTo(expected.ToLowerInvariant());
    }

    /// <summary>Reads, truncates, moves, formats and parses values in the zone of the session.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task CalendarAndText()
    {
        using var scope = Assert.Multiple();
        foreach (var (zone, expression, expected) in Expressions)
        {
            await Conversions(zone, expression, expected);
        }
    }

    /// <summary>Uses one instant for the clock functions and projects local forms into the zone.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Clocks()
    {
        var database = await CreateAsync("Pacific/Kiritimati");
        const string sql = "SELECT current_date = CAST(now() AS DATE) AS d, today() = current_date AS t, localtimestamp = CAST(now() AS TIMESTAMP) AS s, "
            + "localtime = CAST(now() AS TIME) AS c, now() = localtimestamp AS e, date_part('timezone', now()) AS z, "
            + "epoch(now()) - epoch(localtimestamp) AS g, date_diff('minute', now(), localtimestamp) AS m, "
            + "now() + INTERVAL 1 DAY - INTERVAL 1 DAY = now() AS shifted, age(now(), localtimestamp) = INTERVAL 0 DAY AS age, "
            + "timezone('UTC', now()) = CAST(timezone('UTC', now()) AS TIMESTAMP) AS u, epoch(now()) = epoch(CAST(now() AS TIMESTAMPTZ)) AS i, "
            + "CAST(now() AS VARCHAR) = CAST(localtimestamp AS VARCHAR) AS v, now() AS n, now() + INTERVAL 1 DAY AS later, now() - localtimestamp = INTERVAL 0 DAY AS zero";
        var row = await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        const long offset = 50_400;
        foreach (var name in new[] { "d", "t", "s", "c", "e", "shifted", "age", "u", "i", "v", "zero" })
        {
            await Assert.That(row[name] is true).IsTrue().Because(name);
        }

        await Assert.That(row["z"]).IsEqualTo(offset);
        await Assert.That(row["g"]).IsEqualTo((double)-offset);
        await Assert.That(row["m"]).IsEqualTo(0L);
        await Assert.That(((DateTime)row["n"]!).Kind).IsEqualTo(DateTimeKind.Utc);
        await Assert.That(((DateTime)row["later"]!).Kind).IsEqualTo(DateTimeKind.Utc);
        await Assert.That((DateTime)row["n"]! - TimeProvider.System.GetUtcNow().UtcDateTime).IsLessThan(TimeSpan.FromMinutes(1));
    }

    /// <summary>Stores the wall time of the clock in an unzoned column and the instant in a zoned column.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ClockStorage()
    {
        var database = await CreateAsync(Kolkata);
        _ = await database.ExecuteSqlAsync("CREATE TABLE stamps (s TIMESTAMP, z TIMESTAMPTZ)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO stamps VALUES (now(), now())", CancellationToken.None);
        const double offset = 19_800D;
        const double tolerance = 0.001;
        var row = await database.Current.QuerySql("SELECT epoch(s) - epoch(z) AS g, s = z::TIMESTAMP AS e, s <= now() AS l FROM stamps", CancellationToken.None).SingleAsync();
        await Assert.That((double)row["g"]!).IsEqualTo(offset).Within(tolerance);
        await Assert.That(row["e"] is true).IsTrue();
        await Assert.That(row["l"] is true).IsTrue();
    }

    /// <summary>Compares unzoned columns with the wall time of the clock in filters, sets, joins and sorts.</summary>
    /// <param name="condition">Condition that holds for the single row of each group.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("s = now()")]
    [Arguments("s >= now() AND s <= now()")]
    [Arguments("s BETWEEN now() AND now()")]
    [Arguments("s IN (now())")]
    [Arguments("s IN (SELECT now())")]
    [Arguments("d = CAST(now() AS DATE) AND s = now()")]
    [Arguments("EXISTS (SELECT 1 FROM (SELECT now() AS v) x WHERE x.v = s)")]
    [Arguments("s = (SELECT max(v) FROM (SELECT now() AS v) x)")]
    [Arguments("coalesce(s, now()) = now()")]
    [Arguments("CASE WHEN s < now() THEN false WHEN s > now() THEN false ELSE true END")]
    public async Task ClockFilters(string condition) => _ = await (await CreateAsync(Kolkata)).WriteAsync(
        async (tx, token) =>
        {
            const long count = 1;
            _ = await tx.ExecuteSqlAsync("CREATE TABLE stamps (id INTEGER, s TIMESTAMP, d DATE)", token);
            _ = await tx.ExecuteSqlAsync(
                "INSERT INTO stamps SELECT i, localtimestamp + to_seconds(i - 1500), current_date + CAST(i - 1500 AS INTEGER) FROM range(3000) t(i)",
                token);
            var row = await tx.QuerySql($"SELECT count(*) AS n, min(id) AS id FROM stamps WHERE {condition}", token).SingleAsync(token);
            await Assert.That(row["n"]).IsEqualTo(count);
        },
        CancellationToken.None);

    /// <summary>Recovers a copied clock value with the wall time that it had before the file closed.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ClockCopyRecovery()
    {
        const string sql = "SELECT CAST(s AS VARCHAR) AS s, CAST(l AS VARCHAR) AS l, epoch(s) = epoch(l) AS e FROM copied";
        var token = CancellationToken.None;
        var directory = Directory.CreateTempSubdirectory("reactivedb-clock-");
        var path = Path.Combine(directory.FullName, "clock.dbrx");
        try
        {
            object? expected;
            await using (var file = await DatabaseFile.OpenAsync(path, new(), token))
            {
                _ = await file.ExecuteSqlAsync("SET TimeZone = 'Asia/Kolkata'", token);
                _ = await file.ExecuteSqlAsync("CREATE TABLE copied AS SELECT now() AS s, localtimestamp AS l", token);
                var row = await file.Current.QuerySql(sql, token).SingleAsync(token);
                expected = row["l"];
                await Assert.That(row["s"]).IsEqualTo(expected);
                await Assert.That(row["e"] is true).IsTrue();
            }

            await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
            {
                await Assert.That((await replayed.Current.QuerySql(sql, token).SingleAsync(token))["s"]).IsEqualTo(expected);
                await replayed.CheckpointAsync(token);
            }

            await using var recovered = await DatabaseFile.OpenAsync(path, new(), token);
            await Assert.That((await recovered.Current.QuerySql(sql, token).SingleAsync(token))["s"]).IsEqualTo(expected);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Applies the zone to files and to each kind of write.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task FilesAndWrites()
    {
        var token = CancellationToken.None;
        var directory = Directory.CreateTempSubdirectory("reactivedb-zone-copy-");
        var path = Path.Combine(directory.FullName, "moments.csv");
        try
        {
            var database = await CreateAsync(NewYork);
            database.FileTransferRoot = directory.FullName;
            await File.WriteAllTextAsync(path, "id,z\n1,2024-07-01 12:00:00\n2,2024-07-01 12:00:00+00\n", token);
            foreach (var sql in new[]
            {
                "CREATE TABLE moments (id INTEGER PRIMARY KEY, z TIMESTAMPTZ)", "COPY moments FROM 'moments.csv' (HEADER true)",
                "INSERT INTO moments VALUES (3, '2024-01-01 00:00:00'), (4, NULL)", "INSERT INTO moments SELECT 5, TIMESTAMP '2024-07-01 12:00:00'",
                "UPDATE moments SET z = '2024-07-01 12:00:00' WHERE id = 3",
                "MERGE INTO moments m USING (SELECT 4 AS id) s ON m.id = s.id WHEN MATCHED THEN UPDATE SET z = '2024-07-01 12:00:00'",
                "COPY moments TO 'moments.csv' (HEADER true, OVERWRITE true)",
            })
            {
                _ = await database.ExecuteSqlAsync(sql, token);
            }

            const string read = "SELECT string_agg(CAST(CAST(epoch(z) AS BIGINT) AS VARCHAR), ',' ORDER BY id) AS z FROM moments";
            const string expected = "1719849600,1719835200,1719849600,1719849600,1719849600";
            await Assert.That((await database.Current.QuerySql(read, token).SingleAsync(token))["z"]).IsEqualTo(expected);
            await Assert.That(await File.ReadAllTextAsync(path, token)).Contains("2024-07-01 08:00:00-04:00");
            var other = await CreateAsync(Kolkata);
            other.FileTransferRoot = directory.FullName;
            _ = await other.ExecuteSqlAsync("CREATE TABLE moments (id INTEGER PRIMARY KEY, z TIMESTAMPTZ)", token);
            _ = await other.ExecuteSqlAsync("COPY moments FROM 'moments.csv' (HEADER true)", token);
            await Assert.That((await other.Current.QuerySql(read, token).SingleAsync(token))["z"]).IsEqualTo(expected);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Groups and joins the clock instant with equal wall time.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ClockKeys()
    {
        var database = await CreateAsync(Kolkata);
        const string sql = "SELECT count(*) AS n FROM (SELECT now() AS v UNION SELECT localtimestamp AS v) t";
        await Assert.That((await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync())["n"]).IsEqualTo(1L);
    }

    /// <summary>Builds series and rounded histogram boundaries on the local calendar.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task SeriesAndBins()
    {
        var database = await CreateAsync(NewYork);
        const string series = "SELECT CAST(t.d AS VARCHAR) AS d FROM generate_series(TIMESTAMPTZ '2024-03-09 12:00:00', TIMESTAMPTZ '2024-03-11 12:00:00', INTERVAL 1 DAY) t(d)";
        var rows = await database.Current.QuerySql(series, CancellationToken.None).ToArrayAsync();
        await Assert.That(Array.ConvertAll(rows, static row => row["d"]).SequenceEqual(["2024-03-09 12:00:00-05:00", "2024-03-10 12:00:00-04:00", "2024-03-11 12:00:00-04:00"])).IsTrue();
        const string bins = "SELECT CAST(b[1] AS VARCHAR) AS first, CAST(b[4] AS VARCHAR) AS last, len(b) AS n FROM "
            + "(SELECT equi_width_bins(TIMESTAMPTZ '2024-03-09 00:00:00', TIMESTAMPTZ '2024-03-13 00:00:00', 4, true) AS b) t";
        const long count = 4;
        var row = await database.Current.QuerySql(bins, CancellationToken.None).SingleAsync();
        await Assert.That(row["n"]).IsEqualTo(count);
        await Assert.That(row["first"]).IsEqualTo("2024-03-10 00:00:00-05:00");
        await Assert.That(row["last"]).IsEqualTo("2024-03-13 00:00:00-04:00");
    }

    /// <summary>Writes the offset into the text of nested values.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task NestedText()
    {
        var database = await CreateAsync(NewYork);
        const string sql = "SELECT CAST(CAST([TIMESTAMPTZ '2024-07-01 12:00:00+00'] AS VARIANT) AS VARCHAR) AS a, CAST(CAST([TIMESTAMPTZ '0001-01-01 00:00:00+00'] AS VARIANT) AS VARCHAR) AS b";
        var row = await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That((string)row["a"]!).Contains("2024-07-01T08:00:00.0000000-04:00");
        await Assert.That((string)row["b"]!).Contains("0001-12-31 19:03:58-04:56:02 BC");
    }

    /// <summary>Rejects malformed offsets and unknown field names in every zone.</summary>
    /// <param name="expression">Invalid expression.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("TIMESTAMPTZ '2024-01-01 00:00:00+05:30:60'")]
    [Arguments("TIMESTAMPTZ '2024-01-01 00:00:00+05:30:1'")]
    [Arguments("TIMESTAMPTZ '2024-01-01 00:00:00+05:30-01'")]
    [Arguments("TIMESTAMPTZ '2024-01-01 00:00:00+0530:01'")]
    [Arguments("date_trunc('timezone', TIMESTAMPTZ '2024-01-01 00:00:00+00')")]
    [Arguments("date_part('timezone', TIMESTAMP '2024-01-01 00:00:00')")]
    [Arguments("date_part('unknown', TIMESTAMPTZ '2024-01-01 00:00:00+00')")]
    public async Task Invalid(string expression)
    {
        foreach (var zone in new[] { "UTC", NewYork })
        {
            var database = await CreateAsync(zone);
            await Assert.That(async () => await database.Current.QuerySql($"SELECT {expression}", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }

    /// <summary>Creates a database with a session zone.</summary>
    /// <param name="zone">Zone name.</param>
    /// <returns>Database.</returns>
    private static async Task<Database> CreateAsync(string zone)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync($"SET TimeZone = '{zone}'", CancellationToken.None);
        return database;
    }
}
