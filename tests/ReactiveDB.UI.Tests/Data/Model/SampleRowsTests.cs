// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Model;
using ReactiveDB.UI.Features.Model;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Tests.Data.Model;

/// <summary>Fills tables of real databases with sample data.</summary>
public sealed class SampleRowsTests
{
    /// <summary>Tables with an automatic number, unique texts, conditions, a relation and a key of two references.</summary>
    private const string Tables = """
        CREATE TABLE customers (id INTEGER PRIMARY KEY, email VARCHAR(60) NOT NULL UNIQUE, name VARCHAR(30) NOT NULL, city VARCHAR(40), birthday DATE, credit DECIMAL(8,2) NOT NULL);
        CREATE TABLE orders (id INTEGER PRIMARY KEY, customer_id INTEGER NOT NULL REFERENCES customers(id), status VARCHAR(10) NOT NULL CHECK (status IN ('new', 'paid')),
            rating INTEGER CHECK (rating >= 1 AND rating <= 5), ordered_at TIMESTAMP, is_gift BOOLEAN NOT NULL, weight DOUBLE PRECISION);
        CREATE TABLE tags (order_id INTEGER NOT NULL REFERENCES orders(id), customer_id INTEGER NOT NULL REFERENCES customers(id), PRIMARY KEY (order_id, customer_id));
        INSERT INTO customers VALUES (5, 'a@example.com', 'Ana', NULL, NULL, 1);
        """;

    /// <summary>Rows of each table.</summary>
    private const int Rows = 400;

    /// <summary>Times that each table is filled.</summary>
    private const int Runs = 2;

    /// <summary>Rows in a comparison.</summary>
    private const int ComparedRows = 20;

    /// <summary>Fewest rows without a city when a tenth of them is empty.</summary>
    private const int FewestEmpty = 20;

    /// <summary>Most rows without a city when a tenth of them is empty.</summary>
    private const int MostEmpty = 200;

    /// <summary>Names of the tables, parents first.</summary>
    private static readonly string[] Names = ["customers", "orders", "tags"];

    /// <summary>The suggestions fill every source without a conflict, twice in a row.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(ModelSources), nameof(ModelSources.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SuggestionsFillEverySource(string adapter) => ModelSources.RunAsync(adapter, TablesFor(adapter), static async (session, schema) =>
    {
        for (var run = 0; run < Runs; run++)
        {
            foreach (var name in Names)
            {
                await Assert.That(await FillAsync(session, new(CatalogKind.Table, name, schema?.Name ?? (session.Adapter is ModelSources.Native ? "main" : null)), Rows, run)).IsEqualTo(Rows);
            }
        }

        await Assert.That(await SessionReader.TextAsync(session, "SELECT count(*), min(id), max(id) FROM customers")).IsEqualTo("801|5|805");
        await Assert.That(await SessionReader.TextAsync(session, "SELECT count(*), count(DISTINCT status) FROM orders WHERE rating IS NULL OR rating BETWEEN 1 AND 5")).IsEqualTo("800|2");
        await Assert.That(await SessionReader.TextAsync(session, "SELECT count(*) FROM tags t JOIN orders o ON o.id = t.order_id JOIN customers c ON c.id = t.customer_id")).IsEqualTo("800");
        var empty = await SessionReader.TextAsync(session, "SELECT count(*) FROM customers WHERE city IS NULL");
        await Assert.That(int.Parse(empty, System.Globalization.CultureInfo.InvariantCulture)).IsBetween(FewestEmpty, MostEmpty);
    });

    /// <summary>The same selection makes the same rows, another one makes others.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SelectionsAreRepeatable() => ModelSources.RunAsync(ModelSources.Native, TablesFor(ModelSources.Native), static async (session, _) =>
    {
        var table = await SampleTable.ReadAsync(session, new(CatalogKind.Table, Names[0], "main"), CancellationToken.None);
        var first = Text(table, 1);
        await TestContext.Current!.OutputWriter.WriteLineAsync(first);
        await Assert.That(Text(table, 1)).IsEqualTo(first);
        await Assert.That(Text(table, Runs)).IsNotEqualTo(first);
    });

    /// <summary>Wrong settings, missing parents and exhausted keys are explained.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ProblemsAreExplained() => ModelSources.RunAsync(ModelSources.Native, TablesFor(ModelSources.Native), static async (session, _) =>
    {
        var customers = await SampleTable.ReadAsync(session, new(CatalogKind.Table, Names[0], "main"), CancellationToken.None);
        await Assert.That(() => Change(customers, "credit", new(SampleKind.Number, "ten"))).Throws<InputException>().WithMessageContaining("credit: enter the smallest");
        await Assert.That(() => Change(customers, "name", new(SampleKind.Empty))).Throws<InputException>().WithMessageContaining("every row needs a value");
        await Assert.That(() => Drain(Change(customers, "birthday", new(SampleKind.Date, "2025-01-01 to 2024-01-01")))).Throws<InputException>();
        await Assert.That(() => Drain(Change(customers, "id", new(SampleKind.Number, "1 to 50")))).Throws<InputException>().WithMessageContaining("not enough different values for id");
        var tags = await SampleTable.ReadAsync(session, new(CatalogKind.Table, Names[2], "main"), CancellationToken.None);
        await Assert.That(() => Drain(Create(tags, 1))).Throws<InputException>().WithMessageContaining("orders has no rows");
    });

    /// <summary>A unique reference uses every row of the other table once, and tells when there are no more.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(ModelSources), nameof(ModelSources.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task UniqueReferencesUseEveryRow(string adapter) => ModelSources.RunAsync(
        adapter,
        $"{TablesFor(adapter)}CREATE TABLE profiles (customer_id INTEGER NOT NULL PRIMARY KEY, bio VARCHAR(60), FOREIGN KEY (customer_id) REFERENCES customers(id));",
        static async (session, schema) =>
        {
            var name = schema?.Name ?? (session.Adapter is ModelSources.Native ? "main" : null);
            var profiles = new CatalogItem(CatalogKind.Table, "profiles", name);
            await Assert.That(await FillAsync(session, new(CatalogKind.Table, Names[0], name), Rows - 1, 1)).IsEqualTo(Rows - 1);
            await Assert.That(await FillAsync(session, profiles, Rows / Runs, 1)).IsEqualTo(Rows / Runs);
            await Assert.That(async () => await FillAsync(session, profiles, Rows, 1)).Throws<InputException>().WithMessageContaining("only 200 rows of customers can be used");
            await Assert.That(await FillAsync(session, profiles, Rows / Runs, 1)).IsEqualTo(Rows / Runs);
            await Assert.That(await SessionReader.TextAsync(session, "SELECT count(DISTINCT customer_id) FROM profiles")).IsEqualTo("400");
            await Assert.That(async () => await FillAsync(session, profiles, 1, 1)).Throws<InputException>().WithMessageContaining("customers has no unused rows");
        });

    /// <summary>A type of PostgreSQL that lists its values gets those values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ListedTypesGetTheirValues() => ModelSources.RunWithTypesAsync(
        "CREATE TYPE mood AS ENUM ('sad', 'it''s ok', 'happy, really'); CREATE TABLE people (id INTEGER PRIMARY KEY, feels mood NOT NULL);",
        static async (session, schema) =>
        {
            await Assert.That(await FillAsync(session, new(CatalogKind.Table, "people", schema.Name), Rows, 1)).IsEqualTo(Rows);
            await Assert.That(await SessionReader.TextAsync(session, "SELECT DISTINCT feels FROM people ORDER BY 1")).IsEqualTo("sad;it's ok;happy, really");
        });

    /// <summary>Allowed values can contain commas and quotation marks.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ListsKeepCommas() => ModelSources.RunAsync(
        ModelSources.Native,
        "CREATE TABLE moods (id INTEGER PRIMARY KEY, mood VARCHAR NOT NULL CHECK (mood IN ('happy, really', '\"so\", so', 'sad')));",
        static async (session, _) =>
        {
            var item = new CatalogItem(CatalogKind.Table, "moods", "main");
            await Assert.That(await FillAsync(session, item, Rows, 1)).IsEqualTo(Rows);
            await Assert.That(await SessionReader.TextAsync(session, "SELECT DISTINCT mood FROM moods ORDER BY 1")).IsEqualTo("\"so\", so;happy, really;sad");
            var table = await SampleTable.ReadAsync(session, item, CancellationToken.None);
            var texts = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var row in Change(table, "mood", new(SampleKind.Choice, " \"a, b\" , c \"d\", \"open, ,e")).Create(Rows))
            {
                texts.UnionWith([(string)row[^1]!]);
            }

            await Assert.That(string.Join('|', texts)).IsEqualTo("\"open|a, b|c \"d\"|e");
        });

    /// <summary>A canceled run stores nothing, and a large one is fast.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task StoresManyRowsOrNone() => ModelSources.RunAsync(ModelSources.Native, TablesFor(ModelSources.Native), static async (session, _) =>
    {
        const int many = 100_000;
        var item = new CatalogItem(CatalogKind.Table, Names[0], "main");
        var rows = Create(await SampleTable.ReadAsync(session, item, CancellationToken.None), 1);
        using var cancellation = new CancellationTokenSource();
        var progress = new CancelingProgress(cancellation);
        await Assert.That(async () => await SampleForm.StoreAsync(session, item, rows, many, progress, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(await SessionReader.TextAsync(session, "SELECT count(*) FROM customers")).IsEqualTo("1");
        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        Drain(rows, many);
        var made = System.Diagnostics.Stopwatch.GetElapsedTime(start);
        start = System.Diagnostics.Stopwatch.GetTimestamp();
        await Assert.That(await SampleForm.StoreAsync(session, item, rows, many, new Progress<WorkProgress>(), CancellationToken.None)).IsEqualTo(many);
        var stored = System.Diagnostics.Stopwatch.GetElapsedTime(start);
        await TestContext.Current!.OutputWriter.WriteLineAsync($"{many:N0} rows made in {made.TotalMilliseconds:N0} ms, made and stored in {stored.TotalMilliseconds:N0} ms");
    });

    /// <summary>Selects the script for a source.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Script. MySQL ignores references that are written beside a column, and only SQL Server writes row versions.</returns>
    private static string TablesFor(string adapter) => adapter switch
    {
        ModelSources.Native => Tables.Replace("DOUBLE PRECISION", "DOUBLE", StringComparison.Ordinal),
        Servers.MySql => Tables.Replace(
            " REFERENCES customers(id)",
            ", FOREIGN KEY (customer_id) REFERENCES customers(id)",
            StringComparison.Ordinal).Replace(" REFERENCES orders(id)", ", FOREIGN KEY (order_id) REFERENCES orders(id)", StringComparison.Ordinal),
        Servers.SqlServer => Tables.Replace("weight DOUBLE PRECISION", "weight DOUBLE PRECISION, version ROWVERSION", StringComparison.Ordinal),
        _ => Tables,
    };

    /// <summary>Fills a table with the suggested values.</summary>
    /// <param name="session">Source.</param>
    /// <param name="item">Table.</param>
    /// <param name="count">Number of rows.</param>
    /// <param name="selection">Selection of values.</param>
    /// <returns>Number of stored rows.</returns>
    private static async Task<long> FillAsync(IDataSession session, CatalogItem item, long count, int selection)
    {
        var table = await SampleTable.ReadAsync(session, item, CancellationToken.None);
        return await SampleForm.StoreAsync(session, item, Create(table, selection), count, new Progress<WorkProgress>(), CancellationToken.None);
    }

    /// <summary>Uses the suggestions.</summary>
    /// <param name="table">Table.</param>
    /// <param name="selection">Selection of values.</param>
    /// <returns>Rows.</returns>
    private static SampleRows Create(SampleTable table, int selection)
    {
        var rules = new List<SampleRule>();
        foreach (var column in table.Columns)
        {
            rules.Add(column.Suggestion);
        }

        return new(table, rules, selection);
    }

    /// <summary>Uses the suggestions with one change.</summary>
    /// <param name="table">Table.</param>
    /// <param name="name">Changed column.</param>
    /// <param name="rule">New rule.</param>
    /// <returns>Rows.</returns>
    private static SampleRows Change(SampleTable table, string name, SampleRule rule)
    {
        var rules = new List<SampleRule>();
        foreach (var column in table.Columns)
        {
            rules.Add(column.Column.Name == name ? rule : column.Suggestion);
        }

        return new(table, rules, 1);
    }

    /// <summary>Makes all rows.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="count">Number of rows.</param>
    private static void Drain(SampleRows rows, long count = Rows)
    {
        foreach (var row in rows.Create(count))
        {
            _ = row.Length;
        }
    }

    /// <summary>Writes the first rows.</summary>
    /// <param name="table">Table.</param>
    /// <param name="selection">Selection of values.</param>
    /// <returns>Text.</returns>
    private static string Text(SampleTable table, int selection)
    {
        var lines = new List<string>();
        foreach (var row in Create(table, selection).Create(ComparedRows))
        {
            lines.Add(string.Join('|', row));
        }

        return string.Join('\n', lines);
    }

    /// <summary>Cancels the work with the first report.</summary>
    /// <param name="cancellation">Cancellation.</param>
    private sealed class CancelingProgress(CancellationTokenSource cancellation) : IProgress<WorkProgress>
    {
        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public void Report(WorkProgress value) => cancellation.Cancel();
    }
}
