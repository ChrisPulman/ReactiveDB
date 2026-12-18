// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;
using ReactiveUI.Primitives;

namespace Smoke;

/// <summary>Validates SQL behavior in the packaged consumer.</summary>
internal static class SmokeQueryChecks
{
    /// <summary>Checks reactive reads and query behavior.</summary>
    /// <param name="database">Database receiving the sample rows.</param>
    /// <param name="table">Reactive source table.</param>
    /// <param name="input">Input rows for the query checks.</param>
    /// <param name="numbers">SQL table definition.</param>
    /// <returns>Whether every query check passed.</returns>
    internal static async Task<bool> VerifyAsync(
        Database database,
        Table<int, int> table,
        Table<int, int> input,
        TableDefinition<int, int> numbers)
    {
        var columns = new Dictionary<string, Func<int, object?>> { ["id"] = static value => value };
        var rows = await table.ReadAsync()
            .QuerySql("SELECT id FROM numbers WHERE id IS NOT NULL ORDER BY 1 DESC NULLS FIRST, id LIMIT 1", columns)
            .ToSignal()
            .CollectArrayAsync()
            .ConfigureAwait(false);
        if (rows.Length != 1 || rows[0]["id"] is not 1)
        {
            return false;
        }

        await WriteInitialRowsAsync(database, table, numbers).ConfigureAwait(false);
        if (!await VerifyRelationalQueriesAsync(database, table).ConfigureAwait(false))
        {
            return false;
        }

        return await VerifyAggregateQueriesAsync(database, input, columns).ConfigureAwait(false);
    }

    /// <summary>Writes and mutates the initial SQL rows.</summary>
    /// <param name="database">Target database.</param>
    /// <param name="table">Rows to insert.</param>
    /// <param name="numbers">SQL table definition.</param>
    /// <returns>Completes after the SQL mutations finish.</returns>
    private static async Task WriteInitialRowsAsync(Database database, Table<int, int> table, TableDefinition<int, int> numbers) =>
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

    /// <summary>Checks subqueries, recursion and joins.</summary>
    /// <param name="database">Populated database.</param>
    /// <param name="table">Reactive source table.</param>
    /// <returns>Whether every relational query matched.</returns>
    private static async Task<bool> VerifyRelationalQueriesAsync(Database database, Table<int, int> table)
    {
        var catalog = await database.Current.QuerySql("SELECT COUNT(DISTINCT id) AS n FROM numbers WHERE id IS NOT NULL", CancellationToken.None)
            .SingleAsync().ConfigureAwait(false);
        const string combined = "WITH t AS (SELECT id FROM numbers) SELECT id FROM t SEMI JOIN numbers USING (id) UNION BY NAME SELECT id FROM (SELECT id FROM t) AS nested";
        var matchCount = await database.Current.QuerySql(combined, CancellationToken.None).CountAsync().ConfigureAwait(false);
        return await VerifySubqueriesAsync(database).ConfigureAwait(false)
            && await VerifyRecursionAsync(database).ConfigureAwait(false)
            && await VerifyJoinAsync(database).ConfigureAwait(false)
            && catalog["n"] is long count
            && count == table.Current.Rows.Count
            && matchCount == table.Current.Rows.Count;
    }

    /// <summary>Checks nested and correlated scalar queries.</summary>
    /// <param name="database">Populated database.</param>
    /// <returns>Whether both scalar results matched.</returns>
    private static async Task<bool> VerifySubqueriesAsync(Database database)
    {
        const string nested = "SELECT (SELECT MAX(id) FROM numbers) AS peak WHERE 1 IN (SELECT id FROM numbers) AND 1 >= ALL (SELECT id FROM numbers)";
        var nestedRow = await database.Current.QuerySql(nested, CancellationToken.None).SingleAsync().ConfigureAwait(false);

        const string correlated = "SELECT (SELECT MAX(b.id) FROM numbers b WHERE b.id = a.id) AS peak FROM numbers a WHERE EXISTS (SELECT 1 FROM range(1, 2) t(i) WHERE t.i = a.id)";
        var correlatedRow = await database.Current.QuerySql(correlated, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        return nestedRow["peak"] is 1 && correlatedRow["peak"] is 1;
    }

    /// <summary>Checks recursive CTE execution.</summary>
    /// <param name="database">Populated database.</param>
    /// <returns>Whether the recursive result matched.</returns>
    private static async Task<bool> VerifyRecursionAsync(Database database)
    {
        const string recursion = "WITH RECURSIVE t(n) AS (SELECT 1 UNION SELECT n + 1 FROM t WHERE n < 5) SELECT MAX(n) AS peak FROM t";
        var last = await database.Current.QuerySql(recursion, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        const int expectedPeak = 5;
        return last["peak"] is expectedPeak;
    }

    /// <summary>Checks a multi-source join.</summary>
    /// <param name="database">Populated database.</param>
    /// <returns>Whether the join returned the expected row.</returns>
    private static async Task<bool> VerifyJoinAsync(Database database)
    {
        const string joinQuery = "SELECT a.id FROM numbers AS a JOIN range(2) b(id) ON b.id IS NOT DISTINCT FROM a.id JOIN numbers c ON c.id = a.id WHERE c.id > 0";
        var matched = await database.Current.QuerySql(joinQuery, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        return matched["id"] is 1;
    }

    /// <summary>Checks aggregate, scalar, CSV and window queries.</summary>
    /// <param name="database">Populated database.</param>
    /// <param name="input">Input rows used by the join.</param>
    /// <param name="columns">SQL column bindings.</param>
    /// <returns>Whether every query check passed.</returns>
    private static async Task<bool> VerifyAggregateQueriesAsync(
        Database database,
        Table<int, int> input,
        Dictionary<string, Func<int, object?>> columns)
    {
        var current = database.Current.Open(new TableDefinition<int, int>("numbers", static id => id)
            .WithKeyColumn("id", static id => id)
            .WithRowFactory(static values => (int)values["id"]!)).ReadAsync();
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

        const string windowSql = "SELECT ROW_NUMBER() OVER w AS rn, LAG(i IGNORE NULLS) OVER w AS previous,"
            + " SUM(i) OVER (w ROWS 1 PRECEDING) AS rolling, SUM(i) OVER (w ROWS 1 PRECEDING EXCLUDE CURRENT ROW) AS prior_sum"
            + " FROM range(2) t(i) WINDOW w AS (ORDER BY i) QUALIFY rn = 2";
        var window = await database.Current.QuerySql(windowSql, CancellationToken.None).SingleAsync().ConfigureAwait(false);

        const int expectedItems = 3;
        const int expectedRows = 2;
        const decimal expectedSquares = 5M;
        const decimal expectedTotal = 2M;
        using var csv = new StringReader("a,\"b,c\"\n");
        await using var output = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
        _ = await Csv.WriteAsync(Csv.ReadAsync(csv, CancellationToken.None), output, CancellationToken.None).ConfigureAwait(false);

        return VerifyScalarResults(scalar, generated, group, output.ToString(), expectedItems, expectedSquares, expectedTotal)
            && VerifyWindowResults(window)
            && await current.Lag(static _ => 0, static x => x).CountAsync().ConfigureAwait(false) == expectedRows;
    }

    /// <summary>Checks expected aggregate, scalar and CSV output.</summary>
    /// <param name="scalar">Scalar query result.</param>
    /// <param name="generated">Generated SQL result.</param>
    /// <param name="group">Filtered aggregate result.</param>
    /// <param name="csv">Serialized CSV output.</param>
    /// <param name="expectedItems">Expected list length.</param>
    /// <param name="expectedSquares">Expected square sum.</param>
    /// <param name="expectedTotal">Expected aggregate total.</param>
    /// <returns>Whether all aggregate and scalar outputs matched.</returns>
    private static bool VerifyScalarResults(
        IReadOnlyDictionary<string, object?> scalar,
        IReadOnlyDictionary<string, object?> generated,
        IReadOnlyDictionary<string, object?> group,
        string csv,
        int expectedItems,
        decimal expectedSquares,
        decimal expectedTotal) =>
        VerifyScalarFields(scalar, expectedItems, expectedSquares)
            && generated["total"] is decimal total
            && total == expectedTotal
            && csv == "a,\"b,c\"\n"
            && group["total"] is decimal groupTotal
            && groupTotal == expectedTotal;

    /// <summary>Checks scalar query columns.</summary>
    /// <param name="scalar">Scalar query result.</param>
    /// <param name="expectedItems">Expected list length.</param>
    /// <param name="expectedSquares">Expected square sum.</param>
    /// <returns>Whether every scalar column matched.</returns>
    private static bool VerifyScalarFields(IReadOnlyDictionary<string, object?> scalar, int expectedItems, decimal expectedSquares) =>
        scalar["digits"] is "2,1,0"
            && scalar["head"] is 0L
            && scalar["valid"] is true
            && scalar["items"] is IReadOnlyList<object?> items
            && items.Count == expectedItems
            && scalar["squares"] is decimal squares
            && squares == expectedSquares;

    /// <summary>Checks expected window query output.</summary>
    /// <param name="window">Window query result.</param>
    /// <returns>Whether every window result matched.</returns>
    private static bool VerifyWindowResults(IReadOnlyDictionary<string, object?> window) =>
        window["previous"] is 0L
            && window["rolling"] is 1M
            && window["prior_sum"] is 0M;
}
