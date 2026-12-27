// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Charts.Plans;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Views.Charts;

namespace ReactiveDB.UI.Tests.Data.Charts;

/// <summary>Checks the plans of every source and the advice about them.</summary>
public sealed class PlanTests
{
    /// <summary>Name of the table.</summary>
    private const string Table = "tickets";

    /// <summary>Description of a complete read.</summary>
    private const string ReadAll = "Read every row of t";

    /// <summary>Description of a later step.</summary>
    private const string Later = "Work with these rows, or get others from a function or file";

    /// <summary>Rows of the table.</summary>
    private const int Rows = 20_000;

    /// <summary>Number of different values of the searched column.</summary>
    private const int Codes = 2000;

    /// <summary>Query that needs few rows.</summary>
    private const string Search = $"SELECT * FROM {Table} WHERE code = 42";

    /// <summary>Column names and types.</summary>
    private static readonly (string Name, Type Type)[] Columns = [("id", typeof(long)), ("code", typeof(int)), ("text", typeof(string))];

    /// <summary>Lists every available source.</summary>
    /// <returns>Adapter names.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static IEnumerable<string> Sources() => ChartScope.Sources();

    /// <summary>A complete read leads to advice, and the suggested index removes it.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(nameof(Sources))]
    public async Task AdviceRemovesTheScan(string adapter)
    {
        await using var scope = await ChartScope.OpenAsync(adapter);
        var session = scope.Session;
        await scope.StoreAsync(Table, Columns, Rows, static row => [(long)row, row % Codes, $"ticket {row}"]);
        var plan = await PlanReader.ReadAsync(session, Search, false, default);
        await Assert.That(plan.IsMeasured).IsFalse();
        await Assert.That(plan.Source).IsNotEmpty();
        await Assert.That(Scans(plan)).IsEqualTo(1);
        var advice = plan.Findings[0].Advice!;
        await Assert.That(string.Join(',', advice.Columns)).IsEqualTo("code");
        await Assert.That(plan.Findings[0].Text).Contains("every row").Or.Contains("Reads all 20,000 rows");

        // SQLite does not say how many rows match, and an index does not help when it is a large part of the table.
        await Assert.That(plan.Findings[0].Text.Contains("helps when only a few rows match") || adapter is not Servers.Sqlite).IsTrue();
        var form = PlanAdviceForm.Index(session, advice);
        var values = new FormValues(new Dictionary<string, object?> { ["name"] = "tickets_code" });
        await Assert.That(form.Sql!(values)).Contains("CREATE INDEX");
        await form.Submit!(values, new Progress<ReactiveDB.UI.State.WorkProgress>(), default);
        var statistics = PlanAdviceForm.Statistics(session, advice);
        await statistics.Submit!(values, new Progress<ReactiveDB.UI.State.WorkProgress>(), default);
        var better = await PlanReader.ReadAsync(session, Search, true, default);
        await Assert.That(Scans(better)).IsEqualTo(0).Because(better.Source);
        await Assert.That(better.Findings.Count).IsEqualTo(0);
    }

    /// <summary>ReactiveDB gets advice exactly for the conditions that the suggested index answers.</summary>
    /// <param name="condition">Condition.</param>
    /// <param name="expected">Suggested columns, or empty text when no index can help.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("id = 4711 AND price > 9", "id")]
    [Arguments("t.id = -4711 AND text <> 'x' AND length IS NOT NULL", "id")]
    [Arguments("text = 'it''s' AND id = 4", "text,id")]
    [Arguments("id IN (4711, 5) AND price <= 9.5", "id")]
    [Arguments("price = 9.25", "price")]
    [Arguments("id = 4711 AND length > 9", "")]
    [Arguments("id = 4711 AND text LIKE 'a%'", "")]
    [Arguments("id = 4711 AND started > '2024-01-01'", "")]
    [Arguments("\"id\" = 4711", "id")]
    [Arguments("(id = 4711)", "")]
    [Arguments("id = '4711'", "")]
    [Arguments("id = 4711 OR id = 5", "")]
    [Arguments("id > 4711 AND price < 1", "")]
    [Arguments("id = price", "")]
    public async Task AdvisesTheEngine(string condition, string expected)
    {
        await using var session = SourceFactory.CreateMemory(1);
        _ = await session.ExecuteAsync("CREATE TABLE t (id BIGINT, text VARCHAR, price DECIMAL(10,2), length DOUBLE, started TIMESTAMP)", default);
        _ = await session.ExecuteAsync($"INSERT INTO t SELECT i, 'text ' || i, i % 100, i / 7.0, TIMESTAMP '2024-01-01 00:00:00' FROM range({Codes}) r(i)", default);
        var sql = $"SELECT * FROM t WHERE {condition}";
        var plan = await PlanReader.ReadAsync(session, sql, false, default);
        var advice = plan.Findings[0].Advice;
        await Assert.That(string.Join(',', advice?.Columns ?? [])).IsEqualTo(expected);
        _ = await session.ExecuteAsync($"CREATE INDEX found ON t ({(expected.Length == 0 ? "id" : expected)})", default);
        plan = await PlanReader.ReadAsync(session, sql, false, default);
        await Assert.That(Scans(plan)).IsEqualTo(expected.Length == 0 ? 1 : 0);

        // An index that answers the whole condition leaves nothing to filter.
        await Assert.That(plan.Nodes[0].Detail?.Contains("keep the matching rows", StringComparison.Ordinal) ?? false).IsEqualTo(plan.Nodes[0].Condition is not null);
    }

    /// <summary>The work with the rows of several tables is not described as another source, and a step that does nothing is left out.</summary>
    /// <param name="sql">Query.</param>
    /// <param name="expected">Descriptions of the steps after the read of the first table.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT a.id, b.id FROM t a JOIN t b ON a.id = b.id WHERE a.code = 1", $"{ReadAll};{Later}")]
    [Arguments("SELECT a.id, b.id FROM t a JOIN t b ON a.id = b.id", ReadAll)]
    [Arguments("WITH c AS (SELECT id, code FROM t) SELECT code, count(*) FROM c GROUP BY code", Later)]
    public async Task DescribesLaterSteps(string sql, string expected)
    {
        await using var session = SourceFactory.CreateMemory(1);
        _ = await session.ExecuteAsync("CREATE TABLE t (id BIGINT, code BIGINT)", default);
        var plan = await PlanReader.ReadAsync(session, sql, false, default);
        await Assert.That(plan.Nodes[0].Title).IsEqualTo(ReadAll);
        var later = new List<string>();
        for (var index = 1; index < plan.Nodes.Count; index++)
        {
            later.Add(plan.Nodes[index].Title);
        }

        await Assert.That(string.Join(';', later)).IsEqualTo(expected);
        await Assert.That(plan.Note).IsNotNull();
    }

    /// <summary>The plan of a data file does not claim that nothing was read.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MentionsFiles()
    {
        using var folder = new TemporaryDirectory();
        var path = folder.File("t.csv");
        await File.WriteAllTextAsync(path, "id\n1\n2\n");
        await using var session = await SourceFactory.OpenPathAsync(path, default);
        var plan = await PlanReader.ReadAsync(session, "SELECT count(*) FROM read_csv_auto('t.csv')", true, default);
        await Assert.That(plan.Nodes[0].Title).Contains("read them from files");
        await Assert.That(plan.Findings.Count).IsEqualTo(0);
    }

    /// <summary>The query behind live rows of SQLite has a plan of its own.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExplainsLiveReads()
    {
        await using var scope = await ChartScope.OpenAsync(Servers.Sqlite);
        await scope.StoreAsync(Table, Columns, Rows, static row => [(long)row, row % Codes, $"ticket {row}"]);
        var plan = await PlanReader.LiveAsync((ProviderSession)scope.Session, await scope.FindAsync(Table), default);
        await Assert.That(Scans(plan)).IsEqualTo(1);
        await Assert.That(plan.Nodes[0].Title).Contains(Table);
        await Assert.That(plan.Note).IsNotEmpty();
    }

    /// <summary>A measured plan reports the rows of joins, groups and sorts in words.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(nameof(Sources))]
    public async Task MeasuresTheSteps(string adapter)
    {
        await using var scope = await ChartScope.OpenAsync(adapter);
        await scope.StoreAsync(Table, Columns, Rows, static row => [(long)row, row % Codes, $"ticket {row}"]);
        const string sql = $"SELECT a.code, count(*) AS n FROM {Table} AS a JOIN {Table} AS b ON a.id = b.id WHERE a.code < 5 GROUP BY a.code ORDER BY n DESC, a.code";
        var plan = await PlanReader.ReadAsync(scope.Session, sql, true, default);
        await Assert.That(plan.Nodes.Count).IsGreaterThan(0);
        foreach (var (node, depth) in plan.Flatten())
        {
            await Assert.That(PlanText.Accessible(node, depth)).IsNotEmpty();
            await Assert.That(node.Title).DoesNotContain("  ");
        }

        await Assert.That(PlanText.Summary(plan)).IsNotEmpty();
        if (adapter is Servers.SqlServer)
        {
            const int groups = 5;
            await Assert.That(plan.Returned).IsEqualTo(groups);
            await Assert.That(plan.Milliseconds).IsNotNull();
            var reads = 0;
            foreach (var (node, _) in plan.Flatten())
            {
                await Assert.That(node.Milliseconds).IsNotNull().Because(node.Title);
                reads += node.Step is PlanStep.Scan or PlanStep.Index && node.Read >= node.Returned ? 1 : 0;
            }

            await Assert.That(reads).IsGreaterThan(1);
        }
    }

    /// <summary>Only single queries that read data have a plan.</summary>
    /// <param name="sql">Statement.</param>
    /// <param name="expected">Whether it has a plan.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Search, true)]
    [Arguments("WITH a AS (SELECT 1 AS n) SELECT * FROM a", true)]
    [Arguments("SELECT 1; SELECT 2", false)]
    [Arguments("DELETE FROM tickets", false)]
    [Arguments("EXPLAIN SELECT 1", false)]
    [Arguments("SHOW ALL TABLES", false)]
    [Arguments("", false)]
    public async Task FindsQueries(string sql, bool expected)
    {
        await using var session = SourceFactory.CreateMemory(1);
        await Assert.That(PlanReader.Applies(session, sql)).IsEqualTo(expected);
    }

    /// <summary>The text of MySQL 8 becomes steps. No MySQL 8 server is available for the tests.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsTreeText()
    {
        const string text = """
            -> Sort: t.id  (actual time=9.1..9.2 rows=10 loops=1)
                -> Filter: (t.code = 42)  (cost=2030 rows=2000) (actual time=0.4..9.0 rows=10 loops=1)
                    -> Table scan on t  (cost=2030 rows=20000) (actual time=0.3..8.1 rows=20000 loops=1)
            """;
        const double kept = 10;
        const double milliseconds = 9.2;
        var plan = MySqlTreePlan.Read(text);
        var sort = plan.Nodes[0];
        var scan = sort.Children[0].Children[0];
        await Assert.That(sort.Step).IsEqualTo(PlanStep.Sort);
        await Assert.That(scan.Title).IsEqualTo(ReadAll);
        await Assert.That(scan.Condition).IsEqualTo("(t.code = 42)");
        await Assert.That(scan.Read).IsEqualTo(Rows);
        await Assert.That(scan.Returned).IsEqualTo(kept);
        await Assert.That(plan.Milliseconds).IsEqualTo(milliseconds);
    }

    /// <summary>The rows of a SQL Server plan become steps, with the numbers of all threads after a measured run.</summary>
    /// <param name="table">Table as the server writes it.</param>
    /// <param name="name">Name of the table in the statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("[db].[dbo].[t]", "t")]
    [Arguments("[db].[dbo].[odd ]] (name)].[pk t] AS [the ]] table]", "the ] table")]
    [Arguments("[db].[dbo].[odd ]] (name)].[pk t]", "odd ] (name)")]
    public async Task ReadsServerRows(string table, string name)
    {
        const double expected = 10;
        const double returned = 8;
        const double read = 1000;
        const double slowest = 7;
        const int sort = 2;
        const int scanned = 3;
        const string xml = """
            <ShowPlanXML xmlns="http://schemas.microsoft.com/sqlserver/2004/07/showplan"><RelOp NodeId="0" PhysicalOp="Sort"><Sort><RelOp NodeId="1" PhysicalOp="Table Scan"><RunTimeInformation>
            <RunTimeCountersPerThread Thread="1" ActualRows="3" ActualElapsedms="7" ActualRowsRead="400" ActualExecutions="1" ActualExecutionMode="Row" />
            <RunTimeCountersPerThread Thread="2" ActualRows="5" ActualElapsedms="4" ActualRowsRead="600" ActualExecutions="1" ActualExecutionMode="Row" />
            </RunTimeInformation></RelOp></Sort></RelOp></ShowPlanXML>
            """;
        string[] columns = ["StmtText", "StmtId", "NodeId", "Parent", "PhysicalOp", "LogicalOp", "Argument", "DefinedValues", "EstimateRows"];
        object?[][] rows =
        [
            ["SELECT * FROM t", 1, 1, 0, null, null, null, null, expected],
            ["  |--Sort", 1, sort, 1, "Sort", "Sort", "ORDER BY:([id] ASC)", null, expected],
            ["       |--Table Scan", 1, scanned, sort, "Table Scan", "Table Scan", $"OBJECT:({table}), WHERE:([db].[dbo].[t].[code]=(42))", null, expected],
        ];
        var scan = SqlServerPlan.Read(columns, rows).Nodes[0].Children[0];
        await Assert.That(scan.Title).IsEqualTo($"Read every row of {name}");
        await Assert.That(scan.Condition).IsEqualTo("([db].[dbo].[t].[code]=(42))");
        await Assert.That(scan.Expected).IsEqualTo(expected);
        await Assert.That(scan.Returned).IsNull();

        var plan = SqlServerPlan.Read(columns, rows, SqlServerCounter.Parse(xml));
        scan = plan.Nodes[0].Children[0];
        await Assert.That((scan.Returned, scan.Read, scan.Loops, scan.Milliseconds)).IsEqualTo((returned, read, 1, slowest));
        await Assert.That(plan.Nodes[0].OwnMilliseconds).IsEqualTo(0);
    }

    /// <summary>SQL Server measures some steps together with their inputs and others alone, so the slowest step is found in both cases.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FindsTheSlowStepOfBatches()
    {
        const string xml = """
            <ShowPlanXML xmlns="http://schemas.microsoft.com/sqlserver/2004/07/showplan">
            <RelOp NodeId="0" PhysicalOp="Stream Aggregate"><RunTimeCountersPerThread ActualRows="9" ActualElapsedms="40" ActualExecutionMode="Row" /></RelOp>
            <RelOp NodeId="1" PhysicalOp="Hash Match"><RunTimeCountersPerThread ActualRows="9" ActualElapsedms="2" ActualExecutionMode="Batch" /></RelOp>
            <RelOp NodeId="2" PhysicalOp="Index Scan"><RunTimeCountersPerThread ActualRows="9" ActualElapsedms="36" ActualExecutionMode="Batch" /></RelOp>
            </ShowPlanXML>
            """;
        const int first = 2;
        const int second = 3;
        const int third = 4;
        string[] columns = ["StmtText", "NodeId", "Parent", "PhysicalOp", "Argument", "EstimateRows"];
        object?[][] rows =
        [
            ["SELECT", 1, 0, null, null, null],
            ["Aggregate", first, 1, "Stream Aggregate", null, null],
            ["Match", second, first, "Hash Match", null, null],
            ["Scan", third, second, "Index Scan", null, null],
        ];
        var plan = SqlServerPlan.Read(columns, rows, SqlServerCounter.Parse(xml));
        var own = new List<double?>();
        foreach (var (node, _) in plan.Flatten())
        {
            own.Add(node.OwnMilliseconds);
        }

        await Assert.That(string.Join('|', own)).IsEqualTo("2|2|36");
    }

    /// <summary>Counts the complete reads of a plan.</summary>
    /// <param name="plan">Plan.</param>
    /// <returns>The number of steps.</returns>
    private static int Scans(PlanResult plan)
    {
        var count = 0;
        foreach (var (node, _) in plan.Flatten())
        {
            count += node.Step is PlanStep.Scan ? 1 : 0;
        }

        return count;
    }
}
