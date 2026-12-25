// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.State.Code;
using ReactiveDB.UI.State.Code.Functions;

namespace ReactiveDB.UI.Tests.State.Code;

/// <summary>Checks proposals for names and words at a place in a script.</summary>
public sealed class CodeCompletionTests
{
    /// <summary>Database with related tables in two schemas.</summary>
    private const string Setup = """
        CREATE TABLE customers(id INTEGER PRIMARY KEY, name TEXT, order TEXT);
        CREATE TABLE orders(id INTEGER PRIMARY KEY, customer_id INTEGER REFERENCES customers(id), total DOUBLE);
        CREATE SCHEMA archive;
        CREATE TABLE archive.old_orders(id INTEGER, reason TEXT);
        CREATE VIEW big_orders AS SELECT id, total FROM orders WHERE total > 100;
        CREATE MACRO double_it(x) AS x * 2;
        """;

    /// <summary>Longest run of an example on a busy machine.</summary>
    private static readonly TimeSpan ExampleTime = TimeSpan.FromSeconds(20);

    /// <summary>The first proposals are the expected ones.</summary>
    /// <param name="sql">Script. A vertical bar marks the caret.</param>
    /// <param name="expected">Expected inserted texts, separated by semicolons.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT * FROM cu|", "customers")]
    [Arguments("SELECT * FROM old|", "archive.old_orders")]
    [Arguments("SELECT * FROM archive.|", "old_orders")]
    [Arguments("SELECT c.| FROM customers c", "id;name;\"order\"")]
    [Arguments("SELECT customers.na| FROM customers", "name")]
    [Arguments("SELECT * FROM customers c WHERE na|", "name")]
    [Arguments("SELECT * FROM customers c JOIN |", "orders ON orders.customer_id = c.id")]
    [Arguments("SELECT * FROM customers c JOIN orders o ON |", "o.customer_id = c.id")]
    [Arguments("SELECT * FROM customers c JOIN orders o ON o.id = c.id WHERE c.i|", "id")]
    [Arguments("INSERT INTO orders(id, cu|", "customer_id")]
    [Arguments("UPDATE orders SET to|", "total")]
    [Arguments("SELECT x.| FROM (SELECT id, total AS amount, count(*) AS n FROM orders) x", "amount;id;n")]
    [Arguments("WITH big AS (SELECT id AS key, total FROM orders) SELECT ke| FROM big", "key")]
    [Arguments("WITH big AS (SELECT id FROM orders) SELECT * FROM bi|", "big;big_orders")]
    [Arguments("WITH \"first half\" AS (SELECT id FROM orders) SELECT * FROM fir|", "\"first half\"")]
    [Arguments("SELECT (SELECT max(tot| FROM orders) FROM customers", "total")]
    [Arguments("SELECT su|", "sum(")]
    [Arguments("SELECT double|", "double_it(")]
    [Arguments("SELECT * FROM gener|", "generate_series(")]
    [Arguments("SELECT * FROM read_c|", "read_csv(")]
    [Arguments("SELECT st_dist|", "st_distance_spheroid(")]
    [Arguments("sel|", "select")]
    [Arguments("SEL|", "SELECT")]
    [Arguments("SELECT 1; SELECT * FROM orders; SELECT * FROM cus|; SELECT 2", "customers")]
    [Arguments("SELECT total| FROM orders", "total")]
    public async Task ProposesNames(string sql, string expected)
    {
        var inserts = (await FindAsync(sql)).ConvertAll(static item => item.Insert);
        var count = Math.Min(inserts.Count, expected.Split(';').Length);
        await Assert.That(string.Join(';', inserts.GetRange(0, count))).IsEqualTo(expected);
    }

    /// <summary>Data files are proposed with the function that reads them, because their names are not names of tables.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProposesFiles()
    {
        using var directory = new TemporaryDirectory();
        await File.WriteAllTextAsync(directory.File("people.csv"), "id,name\n1,Ann\n");
        await File.WriteAllTextAsync(directory.File("pets.csv"), "id,name\n1,Rex\n");
        await using var session = await FileSession.OpenAsync(directory.Path, CancellationToken.None);
        var inserts = (await FindAsync(session, "SELECT * FROM pe|")).ConvertAll(static item => item.Insert);
        await Assert.That(inserts).Contains("read_csv_auto('people.csv')");
        await Assert.That(inserts).Contains("read_csv_auto('pets.csv')");
    }

    /// <summary>Nothing is proposed inside of texts, comments and numbers, and for new names.</summary>
    /// <param name="sql">Script. A vertical bar marks the caret.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT 'cu|'")]
    [Arguments("SELECT 1 -- cu|")]
    [Arguments("/* cu| */ SELECT 1")]
    [Arguments("SELECT 12|")]
    [Arguments("SELECT id AS cu|")]
    public async Task StaysSilent(string sql) => await Assert.That(await FindAsync(sql)).IsEmpty();

    /// <summary>Columns that two tables share are written with their table, and those of another query are not offered.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task QualifiesSharedColumns()
    {
        var inserts = (await FindAsync("SELECT i| FROM customers c JOIN orders o ON o.customer_id = c.id")).ConvertAll(static item => item.Insert);
        await Assert.That(inserts).Contains("c.id");
        await Assert.That(inserts).Contains("o.id");
        var others = (await FindAsync("SELECT to| FROM customers WHERE id IN (SELECT customer_id FROM orders)")).ConvertAll(static item => item.Insert);
        await Assert.That(others).DoesNotContain("total");
    }

    /// <summary>The function reference explains every function of ReactiveDB, also those that share a meaning under different names.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EveryFunctionIsExplained()
    {
        await using var source = SourceFactory.CreateMemory(1);
        var functions = (await SourceNames.Of(source).ReadAsync()).Functions;
        List<CodeFunction> items = [.. functions.Items];
        await Assert.That(string.Join(',', items.FindAll(static function => function.Description.Length == 0).ConvertAll(static function => function.Name))).IsEmpty()
            .Because("new functions need a line in State/Code/Functions");

        // The functions of enumerations need a type that a database without one cannot show.
        var plain = items.FindAll(static function => function.Example.Length == 0 && !function.Name.StartsWith("enum_", StringComparison.Ordinal)).ConvertAll(static function => function.Name);
        await Assert.That(string.Join(',', plain)).IsEmpty();
        await Assert.That(functions.Find("array_sort")!.Description).IsEqualTo(functions.Find("list_sort")!.Description);
        await Assert.That(functions.Find("array_sort")!.Example).Contains("array_sort(");
    }

    /// <summary>Every example of the function reference runs in ReactiveDB.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExamplesRun()
    {
        await using var source = SourceFactory.CreateMemory(1);
        List<CodeFunction> functions = [.. (await SourceNames.Of(source).ReadAsync()).Functions.Items];
        var failures = new List<string>();
        foreach (var function in functions.FindAll(static function => function.Example.Length != 0 && function.Category != CodeFunction.Files))
        {
            using var limit = new CancellationTokenSource(ExampleTime);
            await using var session = SourceFactory.CreateMemory(1);
            await using var channel = session.OpenChannel();
            try
            {
                await foreach (var result in channel.ExecuteAsync(function.Example, new(0), limit.Token))
                {
                    if (result.Rows is { } rows)
                    {
                        _ = await rows.Rows.CountAsync(limit.Token);
                    }
                }
            }
            catch (Exception error)
            {
                failures.Add($"{function.Name}: {error.Message}");
            }
        }

        await Assert.That(string.Join(Environment.NewLine, failures)).IsEmpty();
    }

    /// <summary>The examples that read files run when the working folder has such files.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FileExamplesRun()
    {
        using var directory = new TemporaryDirectory();
        await File.WriteAllTextAsync(directory.File("sales.csv"), "id,amount\n1,5\n");
        await File.WriteAllTextAsync(directory.File("orders.json"), """[{"id": 1}]""");
        await File.WriteAllTextAsync(directory.File("events.jsonl"), """{"id": 1}""");
        await File.WriteAllTextAsync(directory.File("notes.txt"), "text");
        await using (var stream = File.Create(directory.File("history.parquet")))
        {
            IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { ["id"] = 1L }];
            _ = await Parquet.WriteAsync(rows.ToAsyncEnumerable(), new Dictionary<string, Type> { ["id"] = typeof(long) }, stream, CancellationToken.None);
        }

        await using var session = SourceFactory.CreateMemory(1);
        session.WorkingFolder = directory.Path;
        List<CodeFunction> functions = [.. (await SourceNames.Of(session).ReadAsync()).Functions.Items];
        var examples = functions.FindAll(static function => function.Category == CodeFunction.Files);
        await Assert.That(examples.Count).IsGreaterThan(1);
        foreach (var function in examples)
        {
            var result = await session.ExecuteAsync(function.Example, CancellationToken.None);
            await Assert.That(await result.Rows!.Rows.CountAsync()).IsEqualTo(1).Because(function.Name);
        }
    }

    /// <summary>The functions of every source are read with their arguments.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Tests.Data.Servers), nameof(Tests.Data.Servers.All))]
    public async Task ReadsFunctions(string adapter)
    {
        await using var scope = await Tests.Data.Servers.OpenAsync(adapter);
        var functions = await FunctionReader.ReadAsync(scope.Session, CancellationToken.None);
        await Assert.That(functions.Find("coalesce")!.Description).IsNotEmpty();
        await Assert.That(functions.Find("UPPER")!.Signatures.Count).IsNotEqualTo(0);
    }

    /// <summary>Finds proposals in an open source.</summary>
    /// <param name="session">Source.</param>
    /// <param name="sql">Script. A vertical bar marks the caret.</param>
    /// <returns>The proposals.</returns>
    internal static async Task<List<CompletionItem>> FindAsync(IDataSession session, string sql)
    {
        var catalog = await SourceNames.Of(session).ReadAsync();
        using var buffer = new CodeBuffer();
        var caret = sql.IndexOf('|', StringComparison.Ordinal);
        buffer.Load(sql.Remove(caret, 1));
        var excerpt = CodeExcerpt.Read(buffer.Text, new(buffer.Text, CodeSyntax.Native), CodeSyntax.Native, buffer.Text.Position(caret));
        return [.. new CodeCompletion(CodeSyntax.Native, session.Dialect, catalog, null).Find(excerpt, true).Items];
    }

    /// <summary>Finds proposals in a prepared database.</summary>
    /// <param name="sql">Script. A vertical bar marks the caret.</param>
    /// <returns>The proposals.</returns>
    private static async Task<List<CompletionItem>> FindAsync(string sql)
    {
        await using var session = SourceFactory.CreateMemory(1);
        _ = await session.ExecuteAsync(Setup, CancellationToken.None);
        return await FindAsync(session, sql);
    }
}
