// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Guides;

/// <summary>Verifies that questions are answered by every source.</summary>
public sealed class QuestionSqlTests
{
    /// <summary>Name of the sales in questions.</summary>
    private const string Sales = "sales";

    /// <summary>Name of the cities in questions.</summary>
    private const string Cities = "cities";

    /// <summary>Column that refers to the city.</summary>
    private const string CityId = "city_id";

    /// <summary>Column with whole numbers.</summary>
    private const string Quantity = "quantity";

    /// <summary>Column with exact numbers.</summary>
    private const string Amount = "amount";

    /// <summary>Column with text.</summary>
    private const string Status = "status";

    /// <summary>Name of the main total.</summary>
    private const string TotalSales = "Total sales";

    /// <summary>Table with unusual column names.</summary>
    private const string Groups = "groups";

    /// <summary>Table that refers to the groups.</summary>
    private const string Other = "other";

    /// <summary>Tables with unusual names.</summary>
    private const string UnusualNames = """
        CREATE TABLE groups (id INTEGER, größe INTEGER);
        INSERT INTO groups VALUES (1, 5), (2, 6);
        CREATE TABLE other (group_id INTEGER, rank INTEGER);
        INSERT INTO other VALUES (1, 3), (2, 4);
        """;

    /// <summary>Second value of a sum.</summary>
    private const decimal Half = 0.5M;

    /// <summary>Second value of a division.</summary>
    private const decimal Eight = 8;

    /// <summary>Rows of a limited answer.</summary>
    private const int Few = 2;

    /// <summary>Verifies totals by month and city over two tables, which is the most common question.</summary>
    /// <param name="adapter">Source.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(typeof(GuideSources), nameof(GuideSources.All))]
    public async Task AnswersTotalsByMonthAndCity(string adapter)
    {
        await using var shop = await GuideShop.OpenAsync(adapter);
        var question = Joined(shop) with
        {
            Fields =
            [
                Column(Sales, "sold") with { Label = "month", Period = DatePeriod.Month },
                Column(Cities, "name") with { Label = "city" },
                new(TotalSales) { Calculation = new(new(Sales, Amount), CalculationKind.Multiply, new(Sales, Quantity)), Total = TotalKind.Sum },
                new("Orders") { Total = TotalKind.Rows },
            ],
        };
        var text = await shop.AskAsync(question);
        await Assert.That(Numbers(text)).IsEqualTo("2024-01-01|Lisbon|51|2;2024-01-01|Prague|21|1;2024-03-01|Lisbon|40|1;2024-03-01|Prague|24|1;2024-12-01|Prague|NULL|1");
    }

    /// <summary>Verifies every period of a date and time.</summary>
    /// <param name="adapter">Source.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(typeof(GuideSources), nameof(GuideSources.All))]
    public async Task GroupsByEveryPeriod(string adapter)
    {
        await using var shop = await GuideShop.OpenAsync(adapter);
        var expected = new Dictionary<DatePeriod, string>
        {
            [DatePeriod.Year] = "2024-01-01|6",
            [DatePeriod.Quarter] = "2024-01-01|5;2024-10-01|1",
            [DatePeriod.Month] = "2024-01-01|3;2024-03-01|2;2024-12-01|1",
            [DatePeriod.Week] = "2024-01-01|1;2024-01-15|1;2024-01-29|1;2024-02-26|2;2024-12-30|1",
            [DatePeriod.Day] = "2024-01-05|1;2024-01-20|1;2024-01-31|1;2024-03-02|2;2024-12-30|1",
            [DatePeriod.Hour] = "2024-01-05 08:00:00|1;2024-01-20 09:00:00|1;2024-01-31 23:00:00|1;2024-03-02 08:00:00|1;2024-03-02 10:00:00|1;2024-12-30 12:00:00|1",
            [DatePeriod.MonthOfYear] = "1|3;3|2;12|1",
            [DatePeriod.DayOfWeek] = "1|1;3|1;5|1;6|3",
            [DatePeriod.HourOfDay] = "8|2;9|1;10|1;12|1;23|1",
        };
        foreach (var (period, text) in expected)
        {
            var answer = await shop.AskAsync(Single(shop) with { Fields = [Column(Sales, "sold") with { Period = period }, new("n") { Total = TotalKind.Rows }] });
            await Assert.That(answer.Replace('T', ' ')).IsEqualTo(text).Because($"{period} on {adapter}");
        }

        foreach (var period in (DatePeriod[])[DatePeriod.Year, DatePeriod.Quarter, DatePeriod.Month, DatePeriod.Week, DatePeriod.Day])
        {
            var answer = await shop.AskAsync(Single(shop) with { Fields = [Column(Sales, "day") with { Period = period }, new("n") { Total = TotalKind.Rows }] });
            await Assert.That(answer).IsEqualTo(expected[period]).Because($"{period} of a date on {adapter}");
        }
    }

    /// <summary>Verifies every total.</summary>
    /// <param name="adapter">Source.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(typeof(GuideSources), nameof(GuideSources.All))]
    public async Task CalculatesEveryTotal(string adapter)
    {
        await using var shop = await GuideShop.OpenAsync(adapter);
        var question = Single(shop) with
        {
            Fields =
            [
                new("rows") { Total = TotalKind.Rows },
                Column(Sales, Status) with { Label = "different", Total = TotalKind.Distinct },
                Column(Sales, Amount) with { Label = "sum", Total = TotalKind.Sum },
                Column(Sales, Quantity) with { Label = "average", Total = TotalKind.Average },
                Column(Sales, Amount) with { Label = "smallest", Total = TotalKind.Minimum },
                Column(Sales, "day") with { Label = "last", Total = TotalKind.Maximum },
            ],
        };
        await Assert.That(Numbers(await shop.AskAsync(question))).IsEqualTo("6|2|83.75|2.6667|5.25|2024-12-30");
    }

    /// <summary>Verifies every calculation and a formula.</summary>
    /// <param name="adapter">Source.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(typeof(GuideSources), nameof(GuideSources.All))]
    public async Task CalculatesColumns(string adapter)
    {
        await using var shop = await GuideShop.OpenAsync(adapter);
        var quantity = new QuestionColumn(Sales, Quantity);
        var amount = new QuestionColumn(Sales, Amount);
        var question = Single(shop) with
        {
            Fields =
            [
                new("a") { Calculation = new(quantity, CalculationKind.Add, null, Half) },
                new("b") { Calculation = new(amount, CalculationKind.Subtract, quantity) },
                new("c") { Calculation = new(quantity, CalculationKind.Divide, null, Eight) },
                new("d") { Calculation = new(quantity, CalculationKind.Percent, amount) },
                new("e") { Calculation = new(quantity, CalculationKind.Join, new(Sales, Status)) },
                new("f") { Calculation = new(new(Sales, "day"), CalculationKind.Days, new(Sales, "sold")) },
                new("g") { Calculation = new(quantity, CalculationKind.Divide, null) },
                new("h") { Formula = "quantity * 2 + 1" },
            ],
            Filters = [new(FilterOperator.LessOrEqual, ["3"]) { Column = new(Sales, "id") }],
            Sorts = [new("a", true)],
            Limit = Few,
        };
        await Assert.That(Numbers(await shop.AskAsync(question))).IsEqualTo("4.5|1.25|0.5|76.1905|4 paid|0|NULL|9;2.5|18.5|0.25|9.7561|2 open|0|NULL|5");
    }

    /// <summary>Verifies conditions on columns, whole days, totals and calculations.</summary>
    /// <param name="adapter">Source.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(typeof(GuideSources), nameof(GuideSources.All))]
    public async Task FiltersRowsAndTotals(string adapter)
    {
        await using var shop = await GuideShop.OpenAsync(adapter);
        await Assert.That(await IdsAsync(shop, "sold", FilterOperator.Between, "2024-01-20", "2024-01-31")).IsEqualTo("2;3");
        await Assert.That(await IdsAsync(shop, "sold", FilterOperator.Equal, "2024-03-02")).IsEqualTo("4;5");
        await Assert.That(await IdsAsync(shop, "sold", FilterOperator.Greater, "2024-01-31")).IsEqualTo("4;5;6");
        await Assert.That(await IdsAsync(shop, "sold", FilterOperator.LessOrEqual, "2024-01-05")).IsEqualTo("1");
        await Assert.That(await IdsAsync(shop, "sold", FilterOperator.Less, "2024-01-05 08:30:01")).IsEqualTo("1");
        await Assert.That(await IdsAsync(shop, "day", FilterOperator.GreaterOrEqual, "2024-03-02")).IsEqualTo("4;5;6");
        await Assert.That(await IdsAsync(shop, Status, FilterOperator.Contains, "PA")).IsEqualTo("1;3;4");
        await Assert.That(await IdsAsync(shop, Status, FilterOperator.IsEmpty)).IsEqualTo("5");
        await Assert.That(await IdsAsync(shop, Status, FilterOperator.OneOf, "open", "paid")).IsEqualTo("1;2;3;4;6");
        await Assert.That(await IdsAsync(shop, Amount, FilterOperator.Greater, "8.00")).IsEqualTo("1;2;4");

        var totals = Joined(shop) with
        {
            Fields = [Column(Cities, "name"), new("total") { Column = new(Sales, Amount), Total = TotalKind.Sum }, new("n") { Total = TotalKind.Rows }],
            Filters =
            [
                new(FilterOperator.Greater, ["50"]) { Label = "total" },
                new(FilterOperator.Between, ["2", "3"]) { Label = "n" },
                new(FilterOperator.NotEqual, ["9"]) { Column = new(Sales, "id") },
                new(FilterOperator.StartsWith, ["l"]) { Column = new(Cities, "name") },
            ],
        };
        await Assert.That(Numbers(await shop.AskAsync(totals))).IsEqualTo("Lisbon|70.5|3");

        var calculated = Single(shop) with
        {
            Fields = [Column(Sales, "id"), new("double") { Calculation = new(new(Sales, Quantity), CalculationKind.Multiply, null, Few) }],
            Filters = [new(FilterOperator.GreaterOrEqual, ["8"]) { Label = "double" }, new(FilterOperator.IsNotEmpty, []) { Column = new(Sales, Amount) }],
        };
        await Assert.That(Numbers(await shop.AskAsync(calculated))).IsEqualTo("3|8");
    }

    /// <summary>Verifies that a table can keep rows without a partner, and that a condition can find them.</summary>
    /// <param name="adapter">Source.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(typeof(GuideSources), nameof(GuideSources.All))]
    public async Task KeepsRowsWithoutPartner(string adapter)
    {
        await using var shop = await GuideShop.OpenAsync(adapter);
        Question question = new([shop.Table(Cities), shop.Table(Sales) with { KeepsAll = true, Links = [new(new(Cities, "id"), CityId)] }])
        {
            Fields = [Column(Cities, "name"), Column(Sales, "id") with { Label = "sales", Total = TotalKind.Distinct }],
        };
        await Assert.That(await shop.AskAsync(question)).IsEqualTo("Lisbon|3;Oslo|0;Prague|3");

        var without = question with { Filters = [new(FilterOperator.IsEmpty, []) { Column = new(Sales, "id") }] };
        await Assert.That(await shop.AskAsync(without)).IsEqualTo("Oslo|0");

        var paid = question with { Filters = [new(FilterOperator.Equal, ["paid"]) { Column = new(Sales, Status) }] };
        await Assert.That(await shop.AskAsync(paid)).IsEqualTo("Lisbon|2;Prague|1");
    }

    /// <summary>Verifies questions without chosen columns, different rows and views.</summary>
    /// <param name="adapter">Source.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(typeof(GuideSources), nameof(GuideSources.All))]
    public async Task ShowsWholeTablesAndViews(string adapter)
    {
        await using var shop = await GuideShop.OpenAsync(adapter);
        await Assert.That(await shop.AskAsync(new([shop.Table(Cities)]) { Sorts = [new("name", true)], Limit = 1 })).IsEqualTo("2|Prague|Czechia");

        Question cities = new([shop.Table(Cities), shop.Table(Sales) with { Links = [new(new(Cities, "id"), CityId)] }]) { IsDistinct = true, Sorts = [new("id", false)] };
        await Assert.That(shop.Write(cities)).Contains("DISTINCT");
        var whole = await shop.AskAsync(cities with { IsDistinct = false, Limit = 1 });
        await Assert.That(whole.Split('|').Length).IsEqualTo(shop.Model(Cities).Columns.Count + shop.Model(Sales).Columns.Count);

        var different = Single(shop) with { Fields = [Column(Sales, Status)], IsDistinct = true, Sorts = [new(Status, true)] };
        await Assert.That(await shop.AskAsync(different with { Filters = [new(FilterOperator.IsNotEmpty, []) { Column = new(Sales, Status) }] })).IsEqualTo("paid;open");

        var view = Joined(shop) with { Fields = [Column(Cities, "name"), new("n") { Total = TotalKind.Rows }], Filters = [new(FilterOperator.Equal, ["paid"]) { Column = new(Sales, Status) }] };
        CatalogItem item = new(CatalogKind.View, "paid_by_city", shop.Model(Sales).Item.Schema);
        foreach (var step in shop.Source.Dialect.Create(new TableModel(item, [], [], [], [], []) { Definition = shop.Write(view, true) }))
        {
            _ = await shop.Session.ExecuteAsync(step.Sql, CancellationToken.None);
        }

        await shop.ReloadAsync();
        await Assert.That(await shop.AskAsync(new([shop.Table(item.Name)]) { Sorts = [new("name", false)] })).IsEqualTo("Lisbon|2;Prague|1");
    }

    /// <summary>Verifies that names that are not plain words can be used.</summary>
    /// <param name="adapter">Source.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(typeof(GuideSources), nameof(GuideSources.All))]
    public async Task AcceptsUnusualNames(string adapter)
    {
        await using var shop = await GuideShop.OpenAsync(adapter, UnusualNames);
        Question question = new([shop.Table(Other), shop.Table(Groups) with { Links = [new(new(Other, "group_id"), "id")] }])
        {
            Fields = [Column(Groups, "größe") with { Label = "Größe in cm" }, Column(Other, "rank") with { Label = "order" }, Column(Other, "rank") with { Label = "Order" }],
            Sorts = [new("order", true)],
        };
        await Assert.That(await shop.AskAsync(question)).IsEqualTo("6|4|4;5|3|3");
        await Assert.That(await shop.AskAsync(question with { Filters = [new(FilterOperator.Equal, ["5"]) { Column = new(Groups, "größe") }] })).IsEqualTo("5|3|3");
    }

    /// <summary>Verifies that mistakes are explained instead of being sent to the source.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task ExplainsMistakes()
    {
        await using var shop = await GuideShop.OpenAsync(GuideSources.Native);
        await Assert.That(() => shop.Write(Single(shop) with { Fields = [new("x") { Formula = "1; DROP TABLE sales" }] })).Throws<ArgumentException>();
        await Assert.That(() => shop.Write(Single(shop) with { Fields = [new("x") { Formula = "(1 + 2" }] })).Throws<ArgumentException>();
        await Assert.That(() => shop.Write(Single(shop) with { Fields = [new("x") { Formula = "1 ) FROM sales" }] })).Throws<ArgumentException>();
        await Assert.That(() => shop.Write(Single(shop) with { Filters = [new(FilterOperator.Equal, ["many"]) { Column = new(Sales, Quantity) }] })).Throws<ArgumentException>();
        await Assert.That(() => shop.Write(new([shop.Table(Sales), shop.Table(Cities)]))).Throws<ArgumentException>();
        var bare = new Dictionary<string, TableModel> { [Sales] = shop.Model(Sales) with { Columns = [] } };
        await Assert.That(() => QuestionSql.Write(shop.Source, Single(shop), bare)).Throws<ArgumentException>().WithMessage("sales has no columns.");
    }

    /// <summary>Verifies the SQL for SQL Server, which no test server runs.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task WritesSqlServer()
    {
        await using var shop = await GuideShop.OpenAsync(GuideSources.Native);
        await using ProviderSession session = new(ProviderDialect.SqlServer, string.Empty, "server", "nowhere");
        var question = Single(shop) with
        {
            Fields = [Column(Sales, "sold") with { Label = "month", Period = DatePeriod.Month }, new("Total") { Column = new(Sales, Quantity), Total = TotalKind.Average }],
            Sorts = [new("Total", true)],
            Limit = Few,
        };
        var sql = QuestionSql.Write(GuideSource.Of(session)!, question, new Dictionary<string, TableModel>(StringComparer.Ordinal) { [Sales] = shop.Model(Sales) });
        await Assert.That(sql).IsEqualTo("""
            SELECT TOP (2) DATEFROMPARTS(YEAR([sold]), MONTH([sold]), 1) AS [month],
              avg(1.0 * [quantity]) AS [Total]
            FROM [main].[sales]
            GROUP BY DATEFROMPARTS(YEAR([sold]), MONTH([sold]), 1)
            ORDER BY 2 DESC
            """);
    }

    /// <summary>Verifies the sentence that describes a question.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task DescribesQuestions()
    {
        var question = new Question([new(Sales, Sales), new(Cities, Cities) { Links = [new(new(Sales, CityId), "id")] }])
        {
            Fields =
            [
                Column(Sales, "sold") with { Label = "month of sold", Period = DatePeriod.Month },
                Column(Cities, "name"),
                new(TotalSales) { Calculation = new(new(Sales, Amount), CalculationKind.Multiply, new(Sales, Quantity)), Total = TotalKind.Sum },
            ],
            Filters = [new(FilterOperator.Equal, ["paid"]) { Column = new(Sales, Status) }],
            Sorts = [new(TotalSales, true)],
            Limit = Few,
        };
        await Assert.That(QuestionText.Describe(question)).IsEqualTo(
            "Total sales (sum of amount × quantity) for each month of sold and name of sales with cities, where status is paid, sorted by Total sales from the largest, only the first 2 rows.");
        await Assert.That(QuestionText.Describe(new([new(Sales, Sales)]))).IsEqualTo("Every column of sales.");
        await Assert.That(QuestionText.Describe(new([new(Sales, Sales), new(Cities, Cities)]))).IsEqualTo("Every column of sales and cities.");
        await Assert.That(QuestionText.Describe(new([new(Sales, Sales), new(Cities, Cities), new("homes", Cities)]))).IsEqualTo("Every column of sales, cities and homes.");
    }

    /// <summary>Verifies the tables suggested for a question.</summary>
    /// <param name="adapter">Source.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(typeof(GuideSources), nameof(GuideSources.All))]
    public async Task SuggestsRelatedTables(string adapter)
    {
        await using var shop = await GuideShop.OpenAsync(adapter);
        var forward = RelationHints.Find(Single(shop), shop.Database);
        await Assert.That(forward).HasSingleItem();
        await Assert.That(forward[0].Detail).IsEqualTo("sales.city_id = cities.id");
        await Assert.That(forward[0].IsDeclared).IsTrue();

        var backward = RelationHints.Find(new([shop.Table(Cities)]), shop.Database);
        await Assert.That(backward).HasSingleItem();
        await Assert.That(backward[0].Detail).IsEqualTo("cities.id = sales.city_id");
        await Assert.That(RelationHints.Find(Joined(shop), shop.Database)).IsEmpty();
        await Assert.That(await shop.AskAsync(new([.. Single(shop).Tables, forward[0].Table]) { Fields = [new("n") { Total = TotalKind.Rows }] })).IsEqualTo("6");
    }

    /// <summary>Creates a question about the sales.</summary>
    /// <param name="shop">Source.</param>
    /// <returns>The question.</returns>
    private static Question Single(GuideShop shop) => new([shop.Table(Sales)]);

    /// <summary>Creates a question about the sales with their cities.</summary>
    /// <param name="shop">Source.</param>
    /// <returns>The question.</returns>
    private static Question Joined(GuideShop shop) => new([shop.Table(Sales), shop.Table(Cities) with { Links = [new(new(Sales, CityId), "id")] }]);

    /// <summary>Creates a column of the answer.</summary>
    /// <param name="table">Name of the table within the question.</param>
    /// <param name="name">Column name.</param>
    /// <returns>The column.</returns>
    private static QuestionField Column(string table, string name) => new(name) { Column = new(table, name) };

    /// <summary>Lists the sales that meet a condition.</summary>
    /// <param name="shop">Source.</param>
    /// <param name="column">Column.</param>
    /// <param name="comparison">Comparison.</param>
    /// <param name="values">Values.</param>
    /// <returns>Numbers separated by semicolons.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task<string> IdsAsync(GuideShop shop, string column, FilterOperator comparison, params string[] values) => shop.AskAsync(Single(shop) with
    {
        Fields = [Column(Sales, "id")],
        Filters = [new(comparison, values) { Column = new(Sales, column) }],
        Sorts = [new("id", false)],
    });

    /// <summary>Writes numbers without the digits that depend on the source.</summary>
    /// <param name="text">Rows.</param>
    /// <returns>Rows with numbers of at most four decimals.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Numbers(string text) => string.Join(';', Array.ConvertAll(text.Split(';'), static row => string.Join('|', Array.ConvertAll(row.Split('|'), GuideNumbers.Shorten))));
}
