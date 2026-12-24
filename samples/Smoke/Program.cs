// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Async;

await Smoke.QuerySmokeChecks.VerifyAsync().ConfigureAwait(false);

if (!await Smoke.IntegerWindowChecks.VerifyAsync().ConfigureAwait(false))
{
    return 1;
}

await Smoke.ApplicationTableChecks.VerifyAsync().ConfigureAwait(false);

if (!await Smoke.SqliteChecks.VerifyAsync().ConfigureAwait(false))
{
    return 1;
}

#if FULL_RELEASE
if (!await Smoke.SqliteDiagnosticChecks.VerifyAsync().ConfigureAwait(false))
{
    return 1;
}
#endif

await Smoke.ParquetScanChecks.VerifyAsync().ConfigureAwait(false);

var table = new Table<int, int>(static value => value);

var input = new Table<int, int>(static value => value);

_ = await input.InsertAsync([0, 1]).ConfigureAwait(false);

_ = await input.ReadAsync().InsertInto(table).AsSignal().CollectArrayAsync().ConfigureAwait(false);

var columns = new Dictionary<string, Func<int, object?>> { ["id"] = static value => value };

await Smoke.ArithmeticPredicateChecks.VerifyAsync().ConfigureAwait(false);

await Smoke.IntegerBatchSetChecks.VerifyAsync().ConfigureAwait(false);

await Smoke.CompositeBatchSetChecks.VerifyAsync().ConfigureAwait(false);

await Smoke.DistinctScanChecks.VerifyAsync().ConfigureAwait(false);

var query = table.ReadAsync().QuerySql("SELECT id FROM numbers WHERE id IS NOT NULL ORDER BY 1 DESC NULLS FIRST, id LIMIT 1", columns);

var rows = await query.ToSignal().CollectArrayAsync().ConfigureAwait(false);

if (!await Smoke.SpatialChecks.VerifyAsync().ConfigureAwait(false))
{
    return 1;
}

await Smoke.GeometryStorageChecks.VerifyAsync().ConfigureAwait(false);

if (!await Smoke.SqlCatalogChecks.VerifyAsync().ConfigureAwait(false))
{
    return 1;
}

var database = new Database();

await Smoke.BracketSliceChecks.VerifyAsync().ConfigureAwait(false);

await Smoke.ListDimensionsChecks.VerifyAsync().ConfigureAwait(false);

if (!await Smoke.SqlExecutionChecks.VerifyAsync(database).ConfigureAwait(false))
{
    return 1;
}

await Smoke.TaggedUnionChecks.VerifyAsync().ConfigureAwait(false);

var numbers = new TableDefinition<int, int>("numbers", static id => id)
    .WithKeyColumn("id", static id => id)
    .WithRowFactory(static values => (int)values["id"]!);

if (!await Smoke.NumberChecks.VerifyAsync(database, numbers, table).ConfigureAwait(false))
{
    return 1;
}

var catalog = await database.Current.QuerySql("SELECT COUNT(DISTINCT id) AS n FROM numbers WHERE id IS NOT NULL", CancellationToken.None).SingleAsync().ConfigureAwait(false);

await Smoke.VectorMetricChecks.VerifyAsync().ConfigureAwait(false);

const string combined = "WITH t AS (SELECT id FROM numbers) SELECT id FROM t SEMI JOIN numbers USING (id) UNION BY NAME SELECT id FROM (SELECT id FROM t) AS nested";

var matchCount = await database.Current.QuerySql(combined, CancellationToken.None).CountAsync().ConfigureAwait(false);

await Smoke.StructuralMapChecks.VerifyAsync().ConfigureAwait(false);

if (!await Smoke.SqlExecutionChecks.VerifyNumberQueriesAsync(database).ConfigureAwait(false))
{
    return 1;
}

await Smoke.SqlCompatibilityChecks.VerifyAsync().ConfigureAwait(false);

var current = database.Current.Open(numbers).ReadAsync();

var joined = current.InnerHashJoin(input.ReadAsync(), static x => x, static y => y, static (x, y) => x + y, null, CancellationToken.None);

await Smoke.VectorTextChecks.VerifyAsync().ConfigureAwait(false);

var filtered = joined.ExceptAll(new Table<int, int>(static id => id).ReadAsync());

const string aggregateQuery = "SELECT SUM(id) AS total FROM numbers WHERE id BETWEEN 0 AND 2 AND id IN (0, 2) HAVING total = 2 AND COUNT(*) > 0 ORDER BY ALL DESC";

var group = await filtered.QuerySql(aggregateQuery, columns).SingleAsync().ConfigureAwait(false);

await Smoke.SeriesChecks.VerifyAsync(database.Current).ConfigureAwait(false);

await Smoke.SqlInferredSeriesChecks.VerifyAsync(database.Current).ConfigureAwait(false);

await Smoke.RankedExtremaChecks.VerifyAsync().ConfigureAwait(false);

await Smoke.BitStringChecks.VerifyAsync().ConfigureAwait(false);

await Smoke.ComputedReductionChecks.VerifyAsync().ConfigureAwait(false);

var lag = await current.Lag(static _ => 0, static x => x).CountAsync().ConfigureAwait(false);

await Smoke.FileQueryChecks.VerifyAsync().ConfigureAwait(false);

await Smoke.NestedJsonCopyChecks.VerifyAsync().ConfigureAwait(false);

const decimal expectedTotal = 2M;

using var csv = new StringReader("a,\"b,c\"\n");

await Smoke.FileDialectChecks.VerifyAsync().ConfigureAwait(false);

await Smoke.CsvEscapeChecks.VerifyAsync().ConfigureAwait(false);

await using var output = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);

_ = await Csv.WriteAsync(Csv.ReadAsync(csv, CancellationToken.None), output, CancellationToken.None).ConfigureAwait(false);

if (output.ToString() != "a,\"b,c\"\n")
{
    return 1;
}

await Smoke.WholeFileChecks.VerifyAsync().ConfigureAwait(false);

await Smoke.TextCompressionChecks.VerifyAsync().ConfigureAwait(false);

const string windowSql = "SELECT ROW_NUMBER() OVER w AS rn, LAG(i IGNORE NULLS) OVER w AS previous,"
    + " SUM(i) OVER (w ROWS 1 PRECEDING) AS rolling, SUM(i) OVER (w ROWS 1 PRECEDING EXCLUDE CURRENT ROW) AS prior_sum"
    + " FROM range(2) t(i) WINDOW w AS (ORDER BY i) QUALIFY rn = 2";

var window = await database.Current.QuerySql(windowSql, CancellationToken.None).SingleAsync().ConfigureAwait(false);

await Smoke.ZoneMetadataChecks.VerifyAsync().ConfigureAwait(false);

if (window["previous"] is not 0L || window["rolling"] is not 1M || window["prior_sum"] is not 0M)
{
    return 1;
}

await Smoke.BooleanChecks.VerifyAsync().ConfigureAwait(false);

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
        await Smoke.TupleUnionChecks.WriteAsync(file).ConfigureAwait(false);
    }

    await using (var paged = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None).ConfigureAwait(false))
    {
        await paged.CheckpointFormat3Async(CancellationToken.None).ConfigureAwait(false);
    }

    await using var recovered = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None).ConfigureAwait(false);
    await Smoke.TupleUnionChecks.VerifyAsync(recovered).ConfigureAwait(false);
    const string metadata = "SELECT data_type FROM information_schema.columns WHERE table_name = 'details' AND column_name = 'quantity'";
    var field = await recovered.Current.QuerySql(metadata, CancellationToken.None).SingleAsync().ConfigureAwait(false);
    if (field["data_type"] is not "INTEGER")
    {
        return 1;
    }

    _ = await recovered.ExecuteSqlAsync("INSERT INTO details (code) VALUES (1)", CancellationToken.None).ConfigureAwait(false);
    _ = await recovered.ExecuteSqlAsync("UPDATE details SET quantity = DEFAULT WHERE code = 1", CancellationToken.None).ConfigureAwait(false);
    var matches = await recovered.Current.QuerySql("SELECT code FROM units WHERE code = 1", CancellationToken.None).CountAsync().ConfigureAwait(false);
    _ = await recovered.ExecuteSqlAsync("DROP INDEX copied_id", CancellationToken.None).ConfigureAwait(false);
    var restoredCount = await recovered.Current.QuerySql("SELECT id FROM numbers", CancellationToken.None).CountAsync().ConfigureAwait(false);
    await recovered.CheckpointAsync(CancellationToken.None).ConfigureAwait(false);
    var imported = await recovered.Current.QuerySql("SELECT id FROM amounts WHERE amount = 2", CancellationToken.None).CountAsync().ConfigureAwait(false);

    var ignored = await recovered.ExecuteSqlAsync("INSERT INTO amounts (id, code) VALUES (5, 1) ON CONFLICT(code) DO NOTHING", CancellationToken.None).ConfigureAwait(false);
    const int expectedDetails = 2;
    if (!await Smoke.PortableChecks.VerifyAsync(directory.FullName).ConfigureAwait(false)
        || !await Smoke.DurableChecks.VerifyWritesAsync(recovered, expectedDetails).ConfigureAwait(false) || matches != expectedDetails || restoredCount != lag + 1 || imported != lag || ignored != 0)
    {
        return 1;
    }
}
finally
{
    directory.Delete(recursive: true);
}

await Smoke.CollectionDeclarationChecks.VerifyAsync().ConfigureAwait(false);

#if FULL_RELEASE
if (!await Smoke.IntegerStatisticsChecks.VerifyAsync().ConfigureAwait(false))
{
    return 1;
}

if (!await Smoke.InterchangeChecks.VerifyAsync().ConfigureAwait(false))
{
    return 1;
}
#endif

await Smoke.NumericChecks.VerifyAsync().ConfigureAwait(false);

await Smoke.IeeeChecks.VerifyAsync().ConfigureAwait(false);

return catalog["n"] is long count && count == lag && matchCount == lag && rows.Length == 1 && rows[0]["id"] is 1 && group["total"] is expectedTotal && lag == table.Current.Rows.Count ? 0 : 1;
