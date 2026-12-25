// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Charts;

namespace ReactiveDB.UI.Tests.Data.Charts;

/// <summary>Checks the automatic choice and the calculation of charts.</summary>
public sealed class ChartDataTests
{
    /// <summary>Column with dates.</summary>
    private const string Day = "day";

    /// <summary>Column with numbers.</summary>
    private const string Amount = "amount";

    /// <summary>Column with a few names.</summary>
    private const string Region = "region";

    /// <summary>Column with other numbers.</summary>
    private const string Height = "height";

    /// <summary>Number of rows of a small result.</summary>
    private const int Few = 200;

    /// <summary>Number of rows of a longer result.</summary>
    private const int Many = 10_000;

    /// <summary>Number of rows of a large result.</summary>
    private const int Million = 1_000_000;

    /// <summary>Spreads numbers without an order.</summary>
    private const int Spread = 37;

    /// <summary>Upper limit of spread numbers.</summary>
    private const int Limit = 101;

    /// <summary>First day of the test data.</summary>
    private static readonly DateTime Start = new(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>Names of the regions.</summary>
    private static readonly string[] Regions = ["North", "South", "East", "West"];

    /// <summary>Years without an order.</summary>
    private static readonly int[] Years = [2023, 2021, 2022];

    /// <summary>Dates and numbers become a line.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DrawsDatesAsALine()
    {
        var plain = await SuggestAsync([Day, Amount], static row => [Start.AddDays(row), row * Spread % Limit]);
        await Assert.That((plain.Kind, plain.X, plain.Values[0], plain.Aggregate)).IsEqualTo((ChartKind.Line, Day, Amount, ChartAggregate.None));
        var split = await SuggestAsync([Day, Region, Amount], static row => [Start.AddDays(Math.Floor(row / (double)Regions.Length)), Regions[row % Regions.Length], row]);
        await Assert.That((split.Kind, split.X, split.Split)).IsEqualTo((ChartKind.Line, Day, Region));
    }

    /// <summary>Names become bars, with or without numbers.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DrawsNamesAsBars()
    {
        var numbers = await SuggestAsync([Region, Amount], static row => [Regions[row % Regions.Length], row]);
        await Assert.That((numbers.Kind, numbers.X, numbers.Aggregate)).IsEqualTo((ChartKind.Bar, Region, ChartAggregate.Sum));
        var words = await SuggestAsync([Region], static row => [Regions[row % Regions.Length]]);
        await Assert.That((words.Kind, words.X, words.Aggregate)).IsEqualTo((ChartKind.Bar, Region, ChartAggregate.Count));
    }

    /// <summary>Temperatures and prices are not added.</summary>
    /// <param name="name">Name of the numbers.</param>
    /// <param name="aggregate">Expected calculation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("temperature", nameof(ChartAggregate.Average))]
    [Arguments("unit_price", nameof(ChartAggregate.Average))]
    [Arguments("UnitPrice", nameof(ChartAggregate.Average))]
    [Arguments("price eur", nameof(ChartAggregate.Average))]
    [Arguments("storage", nameof(ChartAggregate.Sum))]
    [Arguments("separate", nameof(ChartAggregate.Sum))]
    public async Task AveragesLevels(string name, string aggregate)
    {
        var settings = await SuggestAsync([Region, name], static row => [Regions[row % Regions.Length], row]);
        await Assert.That($"{settings.Aggregate}").IsEqualTo(aggregate);
        var times = await SuggestAsync([Day, name], static row => [Start.AddDays(row % Regions.Length), row]);
        await Assert.That($"{times.Aggregate}").IsEqualTo(aggregate);
    }

    /// <summary>A heat map shows the numbers that the chart before it showed.</summary>
    /// <param name="kind">Earlier chart.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(nameof(ChartKind.Line))]
    [Arguments(nameof(ChartKind.Histogram))]
    [Arguments(nameof(ChartKind.BoxPlot))]
    public async Task KeepsTheNumbersInAHeatMap(string kind)
    {
        var columns = await ChartRows.ProbeAsync(ChartRows.Of([Day, Region, Amount], Few, static row => [Start.AddDays(Math.Floor(row / (double)Regions.Length)), Regions[row % Regions.Length], row]));
        var before = ChartAdvisor.Change(ChartAdvisor.Suggest(columns)!, Enum.Parse<ChartKind>(kind), columns);
        var map = ChartAdvisor.Change(before, ChartKind.HeatMap, columns);
        await Assert.That($"{string.Join(',', map.Values)} {map.Aggregate}").IsEqualTo($"{Amount} {nameof(ChartAggregate.Sum)}");
        var dots = await SuggestAsync([Height, Amount], static row => [row * Spread % Limit, row * Limit % Spread]);
        var density = ChartAdvisor.Change(dots, ChartKind.HeatMap, await ChartRows.ProbeAsync(ChartRows.Of([Height, Amount], Few, static row => [row * Spread % Limit, row * Limit % Spread])));
        await Assert.That((density.Values.Length, density.Aggregate)).IsEqualTo((0, ChartAggregate.Count));
    }

    /// <summary>Two columns of numbers become dots and one becomes a histogram.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DrawsNumbersAsDots()
    {
        var two = await SuggestAsync([Height, Amount], static row => [row * Spread % Limit, row * Limit % Spread]);
        await Assert.That((two.Kind, two.X, two.Values[0])).IsEqualTo((ChartKind.Scatter, Height, Amount));
        var one = await SuggestAsync([Amount], static row => [row * Spread % Limit]);
        await Assert.That(one.Kind).IsEqualTo(ChartKind.Histogram);
    }

    /// <summary>Rows with the same name are combined, and rare names become one group.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CombinesGroups()
    {
        const int names = 1000;
        var few = ChartRows.Of([Region, Amount], Few, static row => [Regions[row % Regions.Length], 1]);
        var bars = await ChartRows.BuildAsync(few, new(ChartKind.Bar, Region, [Amount], Aggregate: ChartAggregate.Sum));
        await Assert.That(bars.X.Categories.Length).IsEqualTo(Regions.Length);
        await Assert.That(Array.TrueForAll(bars.Series[0].Points, static point => (int)point.Y == Few / Regions.Length)).IsTrue();
        var many = ChartRows.Of([Region, Amount], Many, static row => [$"Shop {row % names}", 1]);
        var donut = await ChartRows.BuildAsync(many, new(ChartKind.Pie, Region, [Amount], Aggregate: ChartAggregate.Sum));
        await Assert.That(donut.X.Categories.Length).IsEqualTo(GroupChart.MaximumSlices);
        await Assert.That(donut.X.Categories[^1]).IsEqualTo(GroupChart.Other);
        await Assert.That(Sum(donut)).IsEqualTo(Many);
        await Assert.That(donut.Note).Contains("1,000 groups");
    }

    /// <summary>The remaining groups are a bar only when it leaves the others long enough to compare.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LeavesOutAnOverwhelmingRest()
    {
        const int names = 1000;
        const int slightlyMore = GroupChart.MaximumBars + 1;
        var settings = new ChartSettings(ChartKind.Bar, Region, [Amount], Aggregate: ChartAggregate.Sum);
        var many = await ChartRows.BuildAsync(ChartRows.Of([Region, Amount], Many, static row => [$"Shop {row % names}", 1]), settings);
        await Assert.That(many.X.Categories.Length).IsEqualTo(GroupChart.MaximumBars);
        await Assert.That(many.X.Categories).DoesNotContain(GroupChart.Other);
        await Assert.That(many.Note).Contains("left out");
        var some = await ChartRows.BuildAsync(ChartRows.Of([Region, Amount], Many, static row => [$"Shop {row % slightlyMore}", 1]), settings);
        await Assert.That(some.X.Categories.Length).IsEqualTo(GroupChart.MaximumBars);
        await Assert.That(some.X.Categories[^1]).IsEqualTo(GroupChart.Other);
    }

    /// <summary>Dates are grouped by a readable length of time, and months without rows stay visible.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GroupsDates()
    {
        const int half = 12;
        const int gap = 60;
        const int months = 3;
        var source = ChartRows.Of([Day, Amount], half + half, static row => [Start.AddDays(row < half ? row : row + gap), 1]);
        var model = await ChartRows.BuildAsync(source, new(ChartKind.Bar, Day, [Amount], Aggregate: ChartAggregate.Sum, Step: ChartStep.Month));
        await Assert.That(model.X.Categories.Length).IsEqualTo(months);
        await Assert.That(model.Series[0].Points[0].Y).IsEqualTo(half);
        await Assert.That(double.IsNaN(model.Series[0].Points[1].Y)).IsTrue();
        await Assert.That(model.X.Title).IsEqualTo("day (monthly)");
    }

    /// <summary>Rows for the first day of each month are never divided into weeks.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeepsTheRhythm()
    {
        const int months = 24;
        var source = ChartRows.Of([Day, Amount], Few, static row => [Start.AddMonths(row % months), 1]);
        var model = await ChartRows.BuildAsync(source, new(ChartKind.Line, Day, [Amount], Aggregate: ChartAggregate.Sum));
        await Assert.That(model.Series[0].Points.Length).IsEqualTo(months);
        await Assert.That(model.X.Title).IsEqualTo("day (monthly)");
    }

    /// <summary>A donut of times shows the largest ones and not the first ones.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ShowsTheLargestSlices()
    {
        const int months = 24;
        const int all = 276;
        var source = ChartRows.Of([Day, Amount], months, static row => [Start.AddMonths(row), row]);
        var model = await ChartRows.BuildAsync(source, new(ChartKind.Pie, Day, [Amount], Aggregate: ChartAggregate.Sum));
        await Assert.That(model.X.Categories![0]).IsEqualTo("2025-12");
        await Assert.That(model.Series[0].Points[0].Y).IsEqualTo(months - 1);
        await Assert.That(Sum(model)).IsEqualTo(all);
    }

    /// <summary>Rows without a name are one more series, so nothing must be added up.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CountsTheUnnamedSeries()
    {
        var groups = Regions.Length + 1;
        var settings = await SuggestAsync([Day, Region, Amount], row => [Start.AddDays(Math.Floor(row / (double)groups)), row % groups < Regions.Length ? Regions[row % groups] : null, row]);
        await Assert.That(settings.Split).IsEqualTo(Region);
        await Assert.That(settings.Aggregate).IsEqualTo(ChartAggregate.None);
    }

    /// <summary>A histogram counts every number once, also on the limits of the ranges.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CountsRanges()
    {
        const int different = 9;
        var source = ChartRows.Of([Amount], Few, static row => [row % (different + 1) is var number && number < different ? number : null]);
        var model = await ChartRows.BuildAsync(source, new(ChartKind.Histogram, null, [Amount]));
        await Assert.That(model.Series[0].Points.Length).IsEqualTo(different);
        await Assert.That(Sum(model)).IsEqualTo(Few - (Few / (different + 1)));
        await Assert.That(model.Note).Contains("20 rows without a value");
    }

    /// <summary>Quartiles of a group match the sorted numbers.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ComputesQuartiles()
    {
        const int groups = 2;
        var source = ChartRows.Of([Region, Amount], groups * Limit, static row => [Regions[row % groups], Math.Floor(row / (double)groups)]);
        var model = await ChartRows.BuildAsync(source, new(ChartKind.BoxPlot, Region, [Amount]));
        var box = model.Series[0].Points[0];
        await Assert.That($"{box.Low} {box.Lower} {box.Y} {box.Upper} {box.High}").IsEqualTo("0 25 50 75 100");
    }

    /// <summary>Groups of numbers and dates stand in the order of the axis, and dates are grouped by a readable length of time.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OrdersBoxes()
    {
        const int fewest = 2;
        var years = ChartRows.Of([Height, Amount], Few, static row => [Years[row % Years.Length], row]);
        var model = await ChartRows.BuildAsync(years, new(ChartKind.BoxPlot, Height, [Amount]));
        await Assert.That(string.Join(' ', model.X.Categories)).IsEqualTo("2021 2022 2023");
        var days = ChartRows.Of([Day, Amount], Limit, static row => [Start.AddDays(Limit - row).AddHours(1), row]);
        model = await ChartRows.BuildAsync(days, new(ChartKind.BoxPlot, Day, [Amount]));
        await Assert.That(model.X.Categories[0]).IsEqualTo("2024-01-01");
        await Assert.That(model.X.Categories.Length).IsBetween(fewest, BoxChart.MaximumBoxes);
        await Assert.That(model.Note).IsNull();
        await Assert.That(model.X.Title).IsEqualTo($"{Day} (weekly)");
    }

    /// <summary>Two columns with the same name can both be drawn.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SeparatesEqualNames()
    {
        var source = ChartRows.Of([Region, Amount, Amount], 1, static _ => ["North", 1, Few]);
        var columns = await ChartRows.ProbeAsync(source);
        await Assert.That(columns[^1].Name).IsNotEqualTo(columns[1].Name);
        var model = await ChartRows.BuildAsync(source, new(ChartKind.Bar, Region, [columns[^1].Name], null, ChartAggregate.Sum));
        await Assert.That(Sum(model)).IsEqualTo(Few);
    }

    /// <summary>A heat map counts the rows for each pair of values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CountsPairs()
    {
        var source = ChartRows.Of([Region, Height], Few, static row => [Regions[row % Regions.Length], row % (Regions.Length + Regions.Length)]);
        var model = await ChartRows.BuildAsync(source, new(ChartKind.HeatMap, Region, [], Height, ChartAggregate.Count));
        await Assert.That(model.Series[0].Points.Length).IsEqualTo(Regions.Length + Regions.Length);
        await Assert.That(Array.TrueForAll(model.Series[0].Points, static point => (int)point.High == Few / (Regions.Length + Regions.Length))).IsTrue();
    }

    /// <summary>One million rows give a bounded number of marks that still show every peak, in bounded memory.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [NotInParallel]
    public async Task CondensesManyRows()
    {
        const int peak = 5000;
        const int peakRow = 333_333;
        const long largest = 20_000_000;
        const int part = 1000;
        var shared = new object?[2];
        var source = ChartRows.Of([Day, Amount], Million, row =>
        {
            (shared[0], shared[1]) = (Start.AddSeconds(row), row == peakRow ? peak : row * Spread % Limit);
            return shared;
        });
        var before = GC.GetTotalMemory(true);
        var model = await ChartRows.BuildAsync(source, new(ChartKind.Line, Day, [Amount]));
        var kept = GC.GetTotalMemory(true) - before;
        await Assert.That(model.Rows).IsEqualTo(Million);
        await Assert.That(model.IsCondensed).IsTrue();
        await Assert.That(model.Series[0].Points.Length).IsLessThanOrEqualTo(LineChart.Columns);
        await Assert.That(Array.Exists(model.Series[0].Points, static point => (int)point.High == peak)).IsTrue();
        await Assert.That(kept).IsLessThan(largest);
        var detail = await ChartRows.BuildAsync(source, model.Settings, new ChartRange(model.X.Minimum, model.X.Minimum + part));
        await Assert.That(detail.IsCondensed).IsFalse();
        await Assert.That(detail.Series[0].Points.Length).IsEqualTo(part + 1);
    }

    /// <summary>A scatter plot of many rows keeps an even sample and tells it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SamplesManyDots()
    {
        const int rows = 100_000;
        const double tolerance = 0.02;
        const double half = 0.5;
        var source = ChartRows.Of([Height, Amount], rows, static row => [row, row]);
        var model = await ChartRows.BuildAsync(source, new(ChartKind.Scatter, Height, [Amount]));
        var points = model.Series[0].Points;
        await Assert.That(points.Length).IsEqualTo(ScatterChart.MaximumPoints);
        await Assert.That(model.X.Maximum).IsGreaterThanOrEqualTo(rows - 1);
        await Assert.That(Array.FindAll(points, static point => point.X < rows * half).Length / (double)points.Length).IsEqualTo(half).Within(tolerance);
        await Assert.That(model.Note).Contains("5,000 of 100,000");
    }

    /// <summary>Marks beside an axis of numbers are round and short.</summary>
    /// <param name="from">First value.</param>
    /// <param name="to">Last value.</param>
    /// <param name="count">Marks that fit.</param>
    /// <param name="expected">Text of the marks.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0, 100, 5, "0 20 40 60 80 100")]
    [Arguments(0, 2_500_000, 5, "0 0.5M 1M 1.5M 2M 2.5M")]
    [Arguments(-0.2, 0.2, 4, "-0.2 -0.1 0 0.1 0.2")]
    public async Task WritesRoundNumbers(double from, double to, int count, string expected) => await Assert.That(Ticks(AxisKind.Number, from, to, count)).IsEqualTo(expected);

    /// <summary>An axis with numbers of rows has no fractions.</summary>
    /// <param name="largest">Largest number of rows.</param>
    /// <param name="count">Marks that fit.</param>
    /// <param name="expected">Text of all marks.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1, 5, "0 1")]
    [Arguments(2, 5, "0 1 2")]
    [Arguments(10, 4, "0 5 10")]
    public async Task CountsWholeRows(int largest, int count, string expected)
    {
        await Assert.That(Ticks(AxisKind.Number, 0, largest, count, true)).IsEqualTo(expected);
        var source = ChartRows.Of([Region, Amount], Few, static row => [Regions[row % Regions.Length], row]);
        ChartSettings[] counted =
        [
            new(ChartKind.Histogram, null, [Amount]),
            new(ChartKind.Bar, Region, [], Aggregate: ChartAggregate.Count),
            new(ChartKind.Line, Amount, [], Aggregate: ChartAggregate.Count),
        ];
        foreach (var settings in counted)
        {
            await Assert.That((await ChartRows.BuildAsync(source, settings)).Y.IsWhole).IsTrue();
        }
    }

    /// <summary>Marks beside an axis of dates name only what changes.</summary>
    /// <param name="hours">Covered time.</param>
    /// <param name="count">Marks that fit.</param>
    /// <param name="expected">First marks.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(12, 4, "1 Jan 03:00 06:00 09:00 12:00")]
    [Arguments(8783, 12, "2024 Feb Mar Apr")]
    [Arguments(262_000, 8, "2025 2030 2035 2040 2045 2050")]
    public async Task WritesRoundDates(int hours, int count, string expected) =>
        await Assert.That(Ticks(AxisKind.Time, ChartValue.Seconds(Start), ChartValue.Seconds(Start.AddHours(hours)), count)).StartsWith(expected);

    /// <summary>Learns columns and suggests a chart.</summary>
    /// <param name="names">Column names.</param>
    /// <param name="row">Creates a row.</param>
    /// <returns>The settings.</returns>
    private static async Task<ChartSettings> SuggestAsync(string[] names, Func<int, object?[]> row) => ChartAdvisor.Suggest(await ChartRows.ProbeAsync(ChartRows.Of(names, Few, row)))!;

    /// <summary>Adds the values of the first series.</summary>
    /// <param name="model">Chart.</param>
    /// <returns>The sum.</returns>
    private static double Sum(ChartModel model)
    {
        var sum = 0D;
        foreach (var point in model.Series[0].Points)
        {
            sum += point.Y;
        }

        return sum;
    }

    /// <summary>Writes the marks of an axis.</summary>
    /// <param name="kind">Kind of the axis.</param>
    /// <param name="from">First value.</param>
    /// <param name="to">Last value.</param>
    /// <param name="count">Marks that fit.</param>
    /// <param name="isWhole">Whether fractions have no meaning.</param>
    /// <returns>Text of all marks.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Ticks(AxisKind kind, double from, double to, int count, bool isWhole = false) =>
        string.Join(' ', Array.ConvertAll(ChartTicks.Create(kind, from, to, count, isWhole), static tick => tick.Text));
}
