// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Async;

var table = new Table<int, int>(static value => value);

var input = new Table<int, int>(static value => value);

_ = await input.InsertAsync([0, 1]).ConfigureAwait(false);

_ = await input.ReadAsync().InsertInto(table).AsSignal().CollectArrayAsync().ConfigureAwait(false);

var columns = new Dictionary<string, Func<int, object?>> { ["id"] = static value => value };

var query = table.ReadAsync().QuerySql("SELECT id FROM numbers WHERE id IS NOT NULL ORDER BY 1 DESC NULLS FIRST, id LIMIT 1", columns);

var rows = await query.ToSignal().CollectArrayAsync().ConfigureAwait(false);

var database = new Database();

if (!await Smoke.PortableChecks.VerifyTextAsync(database.Current).ConfigureAwait(false))
{
    return 1;
}

var numbers = new TableDefinition<int, int>("numbers", static id => id)
    .WithKeyColumn("id", static id => id)
    .WithRowFactory(static values => (int)values["id"]!);

_ = await database.WriteAsync(
    async (transaction, token) =>
    {
        _ = await transaction.Create(numbers).InsertFromAsync(table.ReadAsync(token), token).ConfigureAwait(false);
        _ = await transaction.ExecuteSqlAsync("INSERT INTO numbers VALUES (2)", token).ConfigureAwait(false);
        _ = await transaction.ExecuteSqlAsync("UPDATE numbers SET id = id + 1 WHERE id = 2", token).ConfigureAwait(false);
        const string merge = "INSERT INTO numbers VALUES (3) ON CONFLICT (id) DO UPDATE SET id = excluded.id + 1 WHERE numbers.id = 3";
        _ = await transaction.ExecuteSqlAsync(merge, token).ConfigureAwait(false);
        var deleted = await transaction.ExecuteReturningAsync("DELETE FROM numbers WHERE id = 4 RETURNING id - 3 AS original", token).ConfigureAwait(false);
        if (deleted[0]["original"] is not 1)
        {
            throw new InvalidOperationException("Unexpected deleted row.");
        }
    },
    CancellationToken.None).ConfigureAwait(false);

var catalog = await database.Current.QuerySql("SELECT COUNT(DISTINCT id) AS n FROM numbers WHERE id IS NOT NULL", CancellationToken.None).SingleAsync().ConfigureAwait(false);

const string combined = "WITH t AS (SELECT id FROM numbers) SELECT id FROM t SEMI JOIN numbers USING (id) UNION BY NAME SELECT id FROM (SELECT id FROM t) AS nested";

var matchCount = await database.Current.QuerySql(combined, CancellationToken.None).CountAsync().ConfigureAwait(false);

const string nested = "SELECT (SELECT MAX(id) FROM numbers) AS peak WHERE 1 IN (SELECT id FROM numbers) AND 1 >= ALL (SELECT id FROM numbers)";

var nestedRow = await database.Current.QuerySql(nested, CancellationToken.None).SingleAsync().ConfigureAwait(false);

if (nestedRow["peak"] is not 1)
{
    return 1;
}

const string correlated = "SELECT (SELECT MAX(b.id) FROM numbers b WHERE b.id = a.id) AS peak FROM numbers a WHERE EXISTS (SELECT 1 FROM range(1, 2) t(i) WHERE t.i = a.id)";

var correlatedRow = await database.Current.QuerySql(correlated, CancellationToken.None).SingleAsync().ConfigureAwait(false);

if (correlatedRow["peak"] is not 1)
{
    return 1;
}

const string recursion = "WITH RECURSIVE t(n) AS (SELECT 1 UNION SELECT n + 1 FROM t WHERE n < 5) SELECT MAX(n) AS peak FROM t";

var last = await database.Current.QuerySql(recursion, CancellationToken.None).SingleAsync().ConfigureAwait(false);

const int expectedPeak = 5;

if (last["peak"] is not expectedPeak)
{
    return 1;
}

const string joinQuery = "SELECT a.id FROM numbers AS a JOIN range(2) b(id) ON b.id IS NOT DISTINCT FROM a.id JOIN numbers c ON c.id = a.id WHERE c.id > 0";

var matched = await database.Current.QuerySql(joinQuery, CancellationToken.None).SingleAsync().ConfigureAwait(false);

if (matched["id"] is not 1)
{
    return 1;
}

var current = database.Current.Open(numbers).ReadAsync();

var joined = current.InnerHashJoin(input.ReadAsync(), static x => x, static y => y, static (x, y) => x + y, null, CancellationToken.None);

var filtered = joined.ExceptAll(new Table<int, int>(static id => id).ReadAsync());

const string aggregateQuery = "SELECT SUM(id) AS total FROM numbers WHERE id BETWEEN 0 AND 2 AND id IN (0, 2) HAVING total = 2 AND COUNT(*) > 0 ORDER BY ALL DESC";

var group = await filtered.QuerySql(aggregateQuery, columns).SingleAsync().ConfigureAwait(false);

const string generatedSql = "WITH source(id) AS (VALUES (0), (1) UNION ALL SELECT 1) SELECT SUM(id) AS total FROM source UNION SELECT SUM(n) FROM range(2, 3) t(n)";

var generated = await database.Current.QuerySql(generatedSql, CancellationToken.None).SingleAsync().ConfigureAwait(false);

const string scalarQuery = "SELECT ABS(SUM(CAST(i AS INT) * i) FILTER (WHERE i > 0)) AS squares, LIST(i ORDER BY i DESC) AS items,"
    + " STRING_AGG(i, ',' ORDER BY i DESC) AS digits, FIRST(i ORDER BY i) AS head,"
    + " CASE WHEN COUNT(*) = 3 THEN IF(MAX(i)::DECIMAL(5,2) = 2, TRY_CAST('bad' AS INT) IS NULL, FALSE) ELSE FALSE END AS valid FROM range(3) t(i)"
    + " WHERE DATE '2024-02-29'::TIMESTAMP::DATE = CAST('2024-02-29' AS DATE) AND (i + 1) > 0 AND CONCAT('v', i) LIKE 'v_' HAVING ABS(SUM(i * i)) = 5 AND BOOL_AND(i >= 0) AND LAST(i) = 2";

var scalar = await database.Current.QuerySql(scalarQuery, CancellationToken.None).SingleAsync().ConfigureAwait(false);

const int expectedItems = 3;

const decimal expectedSquares = 5M;

var lag = await current.Lag(static _ => 0, static x => x).CountAsync().ConfigureAwait(false);

const decimal expectedTotal = 2M;

using var csv = new StringReader("a,\"b,c\"\n");

await using var output = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);

_ = await Csv.WriteAsync(Csv.ReadAsync(csv, CancellationToken.None), output, CancellationToken.None).ConfigureAwait(false);

if (scalar["digits"] is not "2,1,0" || scalar["head"] is not 0L
    || scalar["valid"] is not true || scalar["items"] is not IReadOnlyList<object?> { Count: expectedItems }
    || scalar["squares"] is not expectedSquares || generated["total"] is not expectedTotal || output.ToString() != "a,\"b,c\"\n")
{
    return 1;
}

const string windowSql = "SELECT ROW_NUMBER() OVER w AS rn, LAG(i IGNORE NULLS) OVER w AS previous,"
    + " SUM(i) OVER (w ROWS 1 PRECEDING) AS rolling, SUM(i) OVER (w ROWS 1 PRECEDING EXCLUDE CURRENT ROW) AS prior_sum"
    + " FROM range(2) t(i) WINDOW w AS (ORDER BY i) QUALIFY rn = 2";

var window = await database.Current.QuerySql(windowSql, CancellationToken.None).SingleAsync().ConfigureAwait(false);

if (window["previous"] is not 0L || window["rolling"] is not 1M || window["prior_sum"] is not 0M)
{
    return 1;
}

var directory = Directory.CreateTempSubdirectory();

try
{
    var path = Path.Combine(directory.FullName, "smoke.dbrx");
    var schema = new DatabaseSchema().Register(numbers, SmokeJsonContext.Default.Int32Array);
    await using (var file = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None).ConfigureAwait(false))
    {
        _ = await file.WriteAsync(
            async (transaction, token) =>
            {
                _ = await transaction.Create(numbers).InsertFromAsync(current, token).ConfigureAwait(false);
                _ = await transaction.ExecuteSqlAsync("CREATE TABLE readings (samples INTEGER[][])", token).ConfigureAwait(false);
                _ = await transaction.ExecuteSqlAsync("INSERT INTO readings VALUES ([[1,2],[]])", token).ConfigureAwait(false);
                _ = await transaction.ExecuteSqlAsync("CREATE TABLE copied AS SELECT id FROM numbers", token).ConfigureAwait(false);
                _ = await transaction.ExecuteSqlAsync("CREATE SEQUENCE ids", token).ConfigureAwait(false);
                _ = await transaction.ExecuteSqlAsync("CREATE TABLE events (id BIGINT PRIMARY KEY DEFAULT nextval('ids'))", token).ConfigureAwait(false);
                _ = await transaction.ExecuteSqlAsync("INSERT INTO events DEFAULT VALUES", token).ConfigureAwait(false);
                const string create = "CREATE TABLE amounts (id INTEGER PRIMARY KEY, code INTEGER UNIQUE, amount DECIMAL(8,2) DEFAULT 1 CHECK (amount > 0))";
                _ = await transaction.ExecuteSqlAsync(create, token).ConfigureAwait(false);
                _ = await transaction.ExecuteSqlAsync("INSERT INTO amounts (id, code) SELECT id, id AS code FROM copied", token).ConfigureAwait(false);
            },
            CancellationToken.None).ConfigureAwait(false);
        _ = await file.WriteAsync(
            async (transaction, token) =>
            {
                _ = await transaction.Open(numbers).InsertAsync([int.MaxValue], token).ConfigureAwait(false);
                _ = await transaction.ExecuteSqlAsync("CREATE TABLE details (code INT REFERENCES amounts(code))", token).ConfigureAwait(false);
                _ = await transaction.ExecuteSqlAsync("CREATE TABLE places (location STRUCT(city VARCHAR, point INT[2]))", token).ConfigureAwait(false);
                _ = await transaction.ExecuteSqlAsync("INSERT INTO places VALUES (struct_pack(city := 'York', point := [1,2]))", token).ConfigureAwait(false);
                _ = await transaction.ExecuteSqlAsync("CREATE INDEX detail_code ON details(code)", token).ConfigureAwait(false);
                _ = await transaction.ExecuteSqlAsync("CREATE UNIQUE INDEX copied_id ON copied(id)", token).ConfigureAwait(false);
                _ = await transaction.ExecuteSqlAsync("INSERT INTO details SELECT code FROM amounts", token).ConfigureAwait(false);
                _ = await transaction.ExecuteSqlAsync("ALTER TABLE details ADD COLUMN units INT DEFAULT 1", token).ConfigureAwait(false);
                _ = await transaction.ExecuteSqlAsync("ALTER TABLE details RENAME COLUMN units TO quantity", token).ConfigureAwait(false);
                _ = await transaction.ExecuteSqlAsync("CREATE VIEW units (code) AS SELECT code FROM details WHERE quantity = 1", token).ConfigureAwait(false);
                _ = await transaction.ExecuteSqlAsync("UPDATE amounts SET amount = amount + 1", token).ConfigureAwait(false);
            },
            CancellationToken.None).ConfigureAwait(false);
    }

    await using (var paged = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None).ConfigureAwait(false))
    {
        await paged.CheckpointFormat3Async(CancellationToken.None).ConfigureAwait(false);
    }

    await using var recovered = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None).ConfigureAwait(false);
    const string metadata = "SELECT data_type FROM information_schema.columns WHERE table_name = 'details' AND column_name = 'quantity'";
    var field = await recovered.Current.QuerySql(metadata, CancellationToken.None).SingleAsync().ConfigureAwait(false);
    if (field["data_type"] is not "INTEGER")
    {
        return 1;
    }

    _ = await recovered.ExecuteSqlAsync("INSERT INTO details (code) VALUES (1)", CancellationToken.None).ConfigureAwait(false);
    _ = await recovered.ExecuteSqlAsync("UPDATE details SET quantity = DEFAULT WHERE code = 1", CancellationToken.None).ConfigureAwait(false);
    var matches = await recovered.Current.QuerySql("SELECT code FROM units WHERE code = 1", CancellationToken.None).CountAsync().ConfigureAwait(false);
    var plan = recovered.Current.QuerySql("EXPLAIN SELECT code FROM details WHERE code IN (1, 1, -1, NULL) LIMIT 1", CancellationToken.None);
    var candidates = await plan.FirstAsync(static row => row["explain_key"] is "scan_candidate_rows").ConfigureAwait(false);
    _ = await recovered.ExecuteSqlAsync("DROP INDEX copied_id", CancellationToken.None).ConfigureAwait(false);
    var restoredCount = await recovered.Current.QuerySql("SELECT id FROM numbers", CancellationToken.None).CountAsync().ConfigureAwait(false);
    await recovered.CheckpointAsync(CancellationToken.None).ConfigureAwait(false);
    var imported = await recovered.Current.QuerySql("SELECT id FROM amounts WHERE amount = 2", CancellationToken.None).CountAsync().ConfigureAwait(false);
    var ignored = await recovered.ExecuteSqlAsync("INSERT INTO amounts (id, code) VALUES (5, 1) ON CONFLICT(code) DO NOTHING", CancellationToken.None).ConfigureAwait(false);
    const int expectedDetails = 2;
    if (candidates["explain_value"] is not "2" || !await Smoke.PortableChecks.VerifyAsync(directory.FullName).ConfigureAwait(false)
        || !await Smoke.DurableChecks.VerifyWritesAsync(recovered, expectedDetails).ConfigureAwait(false) || matches != expectedDetails || restoredCount != lag + 1 || imported != lag || ignored != 0)
    {
        return 1;
    }
}
finally
{
    directory.Delete(recursive: true);
}

return catalog["n"] is long count && count == lag && matchCount == lag && rows.Length == 1 && rows[0]["id"] is 1 && group["total"] is expectedTotal && lag == table.Current.Rows.Count ? 0 : 1;
