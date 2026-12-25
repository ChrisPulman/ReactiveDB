// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Features.Guides;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Data.Guides;

namespace ReactiveDB.UI.Tests.Features.Guides;

/// <summary>Checks tasks with rows and words that are easy to get wrong.</summary>
public sealed class GuideEdgeTests
{
    /// <summary>Number of rows with documents.</summary>
    private const int Rows = 2;

    /// <summary>Texts with accents, parentheses and capital letters.</summary>
    private const string Texts = """
        CREATE TABLE texts (id INTEGER PRIMARY KEY, body VARCHAR(80));
        INSERT INTO texts VALUES (1, 'Åse Ødegård (Oslo) uses SQL'), (2, 'ann@example.org and bo@example.com');
        """;

    /// <summary>Whole numbers that a calculation does not keep whole.</summary>
    private const string Scores = """
        CREATE TABLE scores (id INTEGER PRIMARY KEY, points INTEGER, price DECIMAL(6,2));
        INSERT INTO scores VALUES (1, 1, 1.15), (2, 2, 2.25), (3, 4, 3.35), (4, NULL, NULL);
        """;

    /// <summary>Two rows, one of them with a document.</summary>
    private const string Documents = """
        CREATE TABLE documents (doc JSON, name VARCHAR(20));
        INSERT INTO documents VALUES ('{"a":1}', 'x'), (NULL, 'y');
        """;

    /// <summary>Pattern with a group that is not a part of the answer.</summary>
    private const string Group = "(?:ann|bo)@";

    /// <summary>Text found by the pattern with a group.</summary>
    private const string GroupedName = "ann@";

    /// <summary>Lists patterns for every available source that knows them.</summary>
    /// <returns>Source, pattern and found text. An empty pattern stands for words with capital letters.</returns>
    public static IEnumerable<(string Adapter, string Pattern, string Expected)> Patterns()
    {
        const string capitals = "SQL";
        foreach (var adapter in GuideSources.All())
        {
            if (adapter is Servers.Sqlite or Servers.SqlServer)
            {
                continue;
            }

            yield return (adapter, string.Empty, capitals);
            yield return (adapter, "[(]Oslo", "(Oslo");
            yield return (adapter, "\\(Oslo\\)", "(Oslo)");
            yield return adapter is Servers.MySql ? (adapter, Group, GroupedName) : (adapter, "([a-z]+)@", "ann");
            if (adapter is Servers.PostgreSql)
            {
                yield return (adapter, Group, GroupedName);
            }
        }
    }

    /// <summary>A word is found exactly as it is written, also with accents.</summary>
    /// <param name="adapter">Source.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(GuideSources), nameof(GuideSources.All))]
    public async Task AccentsAreFound(string adapter)
    {
        await using var shop = await GuideShop.OpenAsync(adapter, Texts);
        await Assert.That(await GuideAnswers.AskAsync(shop, "search-text", "words=Åse; table=texts")).StartsWith("1|[Åse] Ødegård (Oslo)");
    }

    /// <summary>A read-only database is searched without the index that it cannot get, and offers no changes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadOnlyDatabasesCanBeSearched()
    {
        using var directory = new TemporaryDirectory();
        await using var shop = await GuideShop.OpenReadOnlyAsync(Path.Combine(directory.Path, "texts.dbrx"), Texts);
        await Assert.That(await GuideAnswers.AskAsync(shop, "search-text", "words=uses")).StartsWith("1|Åse Ødegård (Oslo) [uses] SQL");
        await Assert.That(shop.Source.CanSaveView).IsFalse();
        foreach (var task in GuideCatalog.For(shop.Source))
        {
            await Assert.That(task.Changes).IsFalse().Because(task.Id);
        }
    }

    /// <summary>Patterns with escaped and grouping parentheses return what they describe.</summary>
    /// <param name="adapter">Source.</param>
    /// <param name="pattern">Pattern, or an empty string for words with capital letters.</param>
    /// <param name="expected">Found texts, or an empty string when the source does not know the pattern.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(GuideEdgeTests), nameof(Patterns))]
    public async Task PatternsAreExact(string adapter, string pattern, string expected)
    {
        await using var shop = await GuideShop.OpenAsync(adapter, Texts);
        var kind = pattern.Length == 0 ? "kind=Word with capital letters" : $"kind=My own pattern; pattern={pattern}";
        var rows = await GuideAnswers.AskAsync(shop, "extract-pattern", $"table=texts; column=body; {kind}");
        await Assert.That(rows[(rows.LastIndexOf('|') + 1)..]).IsEqualTo(expected);
    }

    /// <summary>Patterns are offered only by sources that have a function for them.</summary>
    /// <param name="adapter">Source.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(GuideSources), nameof(GuideSources.All))]
    public async Task PatternsNeedAFunction(string adapter)
    {
        await using var shop = await GuideShop.OpenAsync(adapter, Texts);
        var tasks = SqlList.Map(GuideCatalog.For(shop.Source), static task => task.Id);
        await Assert.That(tasks.Contains("extract-pattern")).IsEqualTo(adapter is not (Servers.Sqlite or Servers.SqlServer));
    }

    /// <summary>A calendar of a table without rows is empty.</summary>
    /// <param name="adapter">Source.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(GuideSources), nameof(GuideSources.All))]
    public async Task EmptyTablesHaveNoDates(string adapter)
    {
        await using var shop = await GuideShop.OpenAsync(adapter, "CREATE TABLE visits (id INTEGER PRIMARY KEY, day MOMENT)");
        await Assert.That(await GuideAnswers.AskAsync(shop, "fill-dates")).IsEmpty();
    }

    /// <summary>The key of a table, whose groups all have one row, is not suggested for subtotals.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeysAreNoGroups()
    {
        await using var shop = await GuideShop.OpenAsync(GuideSources.Native, "CREATE TABLE bookings (id INTEGER PRIMARY KEY, room_id INTEGER, status VARCHAR(10), day DATE)");
        var script = await GuideAnswers.WriteAsync(shop, "subtotals", "table=bookings");
        await Assert.That(script.Meaning).Contains("status").And.DoesNotContain("room_id");
    }

    /// <summary>Calculated columns have headings in plain words in every source, also when the table has a column with that name.</summary>
    /// <param name="adapter">Source.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(GuideSources), nameof(GuideSources.All))]
    public async Task HeadingsAreWords(string adapter)
    {
        await using var shop = await GuideShop.OpenAsync(
            adapter,
            """
            CREATE TABLE sales (id INTEGER PRIMARY KEY, quantity INTEGER); INSERT INTO sales VALUES (1, 4), (2, 6);
            CREATE TABLE races (id INTEGER PRIMARY KEY, place VARCHAR(10), points INTEGER); INSERT INTO races VALUES (1, 'Oslo', 7), (2, 'Oslo', 9)
            """);
        await Assert.That(await HeadingsAsync("rank", "table=sales; order=quantity")).EndsWith("quantity|Place");
        await Assert.That(await HeadingsAsync("compare-previous", "table=sales; value=quantity")).EndsWith("quantity|Previous value|Change|Change in percent");
        await Assert.That(await HeadingsAsync("rank", "table=races; order=points")).EndsWith("points|Place_2");

        async Task<string> HeadingsAsync(string task, string chosen)
        {
            var script = await GuideAnswers.WriteAsync(shop, task, chosen);
            var result = await shop.Session.ExecuteAsync(script.Query, CancellationToken.None);
            _ = await SessionReader.TextAsync(result.Rows!.Rows);
            return string.Join('|', result.Rows.Columns.Current);
        }
    }

    /// <summary>The limits of ranges have no rounding errors where the division by the number of ranges has none.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RangesHaveExactLimits()
    {
        await using var shop = await GuideShop.OpenAsync(
            GuideSources.Native,
            """
            CREATE TABLE levels (id INTEGER PRIMARY KEY, share DOUBLE);
            INSERT INTO levels VALUES (1, 0), (2, 0.35), (3, 1);
            """);
        var script = await GuideAnswers.WriteAsync(shop, "histogram", "table=levels; value=share; parts=10");
        await Assert.That(await SessionReader.TextAsync(shop.Session, script.Query)).IsEqualTo("0|0.1|1;0.3|0.4|1;0.9|1|1");
    }

    /// <summary>A comparison of two columns starts with different ones, and every number becomes a row at first except the keys.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FieldsStartWithDifferentColumns()
    {
        const string table = "table=lines";
        await using var shop = await GuideShop.OpenAsync(
            GuideSources.Native,
            """
            CREATE TABLE lines (order_id INTEGER, product_id INTEGER, quantity INTEGER, price DECIMAL(6,2), PRIMARY KEY (order_id, product_id));
            INSERT INTO lines VALUES (1, 2, 3, 4.50);
            CREATE TABLE visits (id INTEGER PRIMARY KEY, arrived TIMESTAMP, status VARCHAR, remark VARCHAR);
            INSERT INTO visits VALUES (1, TIMESTAMP '2024-01-02 03:04:05', 'open', 'late'), (2, TIMESTAMP '2024-01-03 03:04:05', 'open', 'early');
            CREATE TABLE prices (id INTEGER PRIMARY KEY, since TIMESTAMP, price DECIMAL(6,2));
            INSERT INTO prices VALUES (1, TIMESTAMP '2024-01-01 00:00:00', 2.50);
            """);
        await Assert.That((await GuideAnswers.WriteAsync(shop, "correlation", table)).Meaning).StartsWith("How price changes with quantity.");
        await Assert.That((await GuideAnswers.WriteAsync(shop, "pivot", table)).Meaning).IsEqualTo("number of rows for each product_id, with one column for each value of order_id.");
        var rows = await GuideAnswers.WriteAsync(shop, "unpivot", table);
        await Assert.That(rows.Meaning).IsEqualTo("One row of lines for each of the columns quantity and price.");
        await Assert.That(rows.Query).DoesNotContain("CAST");
        await Assert.That((await GuideAnswers.WriteAsync(shop, "nearest-time")).Meaning).IsEqualTo("Every row of visits with since and price from the latest earlier row of prices.");
        await Assert.That((await GuideAnswers.WriteAsync(shop, "split-text", "table=visits")).Meaning).IsEqualTo("One row for each part of remark.");
    }

    /// <summary>The totals and dates of a view can be used, although the source does not tell the types of calculated columns.</summary>
    /// <param name="adapter">Source.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(GuideSources), nameof(GuideSources.All))]
    public async Task ViewsCanBeUsed(string adapter)
    {
        const string monthly = "monthly";
        const string total = "total";
        await using var shop = await GuideShop.OpenAsync(adapter);
        const string view = "CREATE VIEW monthly AS SELECT status, sum(quantity) AS total, max(id) AS newest, upper(status) AS label FROM sales WHERE status IS NOT NULL GROUP BY status";
        _ = await shop.Session.ExecuteAsync(view, CancellationToken.None);
        await shop.ReloadAsync();
        await Assert.That(await GuideAnswers.AskAsync(shop, "running-total", "table=monthly; value=total; order=newest")).IsEqualTo("paid|6|4|PAID|6;open|7|6|OPEN|13");
        var question = new Question([shop.Table(monthly)]);
        var columns = new QuestionColumns(shop.Source, question, new Dictionary<string, TableModel> { [monthly] = shop.Model(monthly) });
        await Assert.That(columns.CanAdd(new(monthly, total))).IsTrue();
        await Assert.That(columns.CanAdd(new(monthly, "status"))).IsFalse();

        // SQLite knows no type for a calculated column, so that it can hold anything.
        await Assert.That(columns.CanAdd(new(monthly, "label"))).IsEqualTo(shop.Source.Flavor is SqlFlavor.Sqlite);
    }

    /// <summary>The totals of the views in the sample shop can be compared by month without a choice of columns.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ViewsOfTheSampleCanBeUsed()
    {
        await using var shop = await GuideShop.OpenSampleAsync();
        var script = await GuideAnswers.WriteAsync(shop, "running-total", "table=sales_by_month; value=revenue");
        await Assert.That(script.Meaning).IsEqualTo("Every row with the total of revenue up to this row, in the order of month.");
        await Assert.That(await GuideAnswers.ReadAsync(shop, script)).StartsWith("2024-01-01");
    }

    /// <summary>The preview shows the values that are stored, although a column rounds them.</summary>
    /// <param name="adapter">Source.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(GuideSources), nameof(GuideSources.All))]
    public async Task PreviewsShowStoredValues(string adapter)
    {
        foreach (var chosen in new[]
        {
            "fill-empty: table=scores; column=points; how=the average",
            "change-values: table=scores; column=points; how=multiply by; entered=1.5",
            "change-values: table=scores; column=price; how=multiply by; entered=1.5",
        })
        {
            await using var shop = await GuideShop.OpenAsync(adapter, Scores);
            var sample = new GuideCase(chosen, string.Empty);
            var script = await GuideAnswers.WriteAsync(shop, sample.Task, sample.Chosen);
            var column = script.Change!.Statements[0].Contains("points", StringComparison.Ordinal) ? "points" : "price";
            var preview = await shop.RunAsync($"SELECT id, {shop.Source.Dialect.Column($"{column} after")} FROM ({script.Query}) AS q ORDER BY 1");
            _ = await ChangeRunner.ApplyAsync(shop.Session, script.Change!, "Test", CancellationToken.None);
            var stored = await shop.RunAsync($"SELECT id, {column} FROM scores WHERE {(preview.Contains(';', StringComparison.Ordinal) ? "id < 4" : "id = 4")} ORDER BY 1");
            await Assert.That(preview).IsEqualTo(stored).Because(chosen);
        }
    }

    /// <summary>Documents can be replaced, and a table that starts with documents can get a key.</summary>
    /// <param name="adapter">Source.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(GuideSources), nameof(GuideSources.All))]
    public async Task DocumentsAreNoObstacle(string adapter)
    {
        await using var shop = await GuideShop.OpenAsync(adapter, adapter is Servers.SqlServer ? Documents.Replace("JSON", "NVARCHAR(MAX)", StringComparison.Ordinal) : Documents);
        if (shop.Source.Flavor is not SqlFlavor.Sqlite)
        {
            var key = await GuideAnswers.WriteAsync(shop, "add-key", "table=documents");
            await Assert.That((await shop.RunAsync(key.Query)).Split(';').Length).IsEqualTo(Rows);
            _ = await ChangeRunner.ApplyAsync(shop.Session, key.Change!, "Test", CancellationToken.None);
            await shop.ReloadAsync();
        }

        var script = await GuideAnswers.WriteAsync(shop, "change-values", "table=documents; column=doc; entered={\"b\":2}");
        await Assert.That((await shop.RunAsync(script.Query)).Split(';').Length).IsEqualTo(Rows);
        _ = await ChangeRunner.ApplyAsync(shop.Session, script.Change!, "Test", CancellationToken.None);
        await Assert.That(await shop.RunAsync("SELECT count(*) FROM documents WHERE doc IS NOT NULL")).IsEqualTo("2");
    }
}
