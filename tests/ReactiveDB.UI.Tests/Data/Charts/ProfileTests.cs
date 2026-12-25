// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Charts;

namespace ReactiveDB.UI.Tests.Data.Charts;

/// <summary>Checks the summaries of columns.</summary>
public sealed class ProfileTests
{
    /// <summary>Rows of the profiled table. This is more than the first look reads.</summary>
    private const int Rows = 12_000;

    /// <summary>Rows of a small table.</summary>
    private const int FewRows = 1000;

    /// <summary>Number of different cities.</summary>
    private const int Cities = 7;

    /// <summary>Every row at this distance has no city.</summary>
    private const int Gap = 4;

    /// <summary>Row with an unusual amount.</summary>
    private const int UnusualRow = 500;

    /// <summary>Unusual amount.</summary>
    private const double Unusual = 90_000;

    /// <summary>Number of different usual amounts.</summary>
    private const int Amounts = 100;

    /// <summary>Fraction of the usual amounts.</summary>
    private const double Fraction = 0.5;

    /// <summary>Number of different days.</summary>
    private const int Days = 365;

    /// <summary>Number of different codes.</summary>
    private const int Codes = 50;

    /// <summary>Characters that a line with short numbers stays below.</summary>
    private const int LongestLine = 80;

    /// <summary>Name of the profiled table.</summary>
    private const string Table = "visits";

    /// <summary>Column names and types.</summary>
    private static readonly (string Name, Type Type)[] Columns =
    [
        ("id", typeof(long)), ("city", typeof(string)), ("amount", typeof(double)), ("day", typeof(DateTime)), ("code", typeof(string)), ("nothing", typeof(string)), ("same", typeof(int)),
    ];

    /// <summary>Lists every available source.</summary>
    /// <returns>Adapter names.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static IEnumerable<string> Sources() => ChartScope.Sources();

    /// <summary>A few rows give exact numbers, and the complete table gives them as well.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(nameof(Sources))]
    public async Task DescribesEverySource(string adapter)
    {
        await using var scope = await ChartScope.OpenAsync(adapter);
        await scope.StoreAsync(Table, Columns, Rows, Row);
        var target = ProfileTarget.Of(scope.Session, await scope.Session.DescribeAsync(await scope.FindAsync(Table), default));
        var sample = await ProfileReader.ReadSampleAsync(target, default);
        await Assert.That(sample[0].Rows).IsEqualTo(ProfileReader.SampleRows);
        await Assert.That(await ProfileReader.CountAsync(target, default)).IsEqualTo(Rows);
        var all = await ProfileReader.ReadAllAsync(target, sample, null, default);
        await Assert.That(Describe(all, "id")).IsEqualTo("12000 12000 0 11999");
        await Assert.That(Describe(all, "city")).IsEqualTo("12000 9000 city 0 city 6");
        await Assert.That(Describe(all, "nothing")).IsEqualTo("12000 0  ");
        await Assert.That(all[0].Average!.Value).IsEqualTo((Rows - 1) * Fraction).Within(1);
        await Assert.That(all[1].Distinct).IsEqualTo(Cities);
        await Assert.That(all[3].Kind is AxisKind.Time || all[3].Likeness is AxisKind.Time).IsTrue();
        await Assert.That(all[3].Minimum!).StartsWith("2024-01-01");
        await Assert.That(all[0].IsSampled).IsTrue();
        var city = await ProfileReader.ReadColumnAsync(target, 1, null, default);
        await Assert.That(city.IsSampled).IsFalse();
        await Assert.That(city.Top[0].Count).IsEqualTo((Rows - (Rows / Gap) + Cities - 1) / Cities);
    }

    /// <summary>Hints name columns that deserve a look.</summary>
    /// <param name="column">Column name.</param>
    /// <param name="hint">Expected first hint.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("id", "Every value is different, so it can identify a row")]
    [Arguments("city", "Empty in 25% of the rows")]
    [Arguments("amount", "Values far from the others, such as 90000")]
    [Arguments("code", "Text that contains only numbers")]
    [Arguments("nothing", "Always empty")]
    [Arguments("same", "The same value in every row")]
    public async Task FindsHints(string column, string hint)
    {
        await using var scope = await ChartScope.OpenAsync(ChartScope.Engine);
        await scope.StoreAsync(Table, Columns, FewRows, Row);
        var target = ProfileTarget.Of(scope.Session, await scope.Session.DescribeAsync(await scope.FindAsync(Table), default));
        var summary = Array.Find(await ProfileReader.ReadSampleAsync(target, default), entry => entry.Name == column)!;
        await Assert.That(QualityHint.Find(summary)[0].Text).IsEqualTo(hint);
    }

    /// <summary>A database without a type for dates keeps them as text.</summary>
    /// <param name="type">Declared type.</param>
    /// <param name="isTime">Whether the texts are dates.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("DATETIME", true)]
    [Arguments("TEXT", false)]
    public async Task RecognizesDeclaredDates(string type, bool isTime)
    {
        var statistics = new ColumnStatistics("day", type);
        statistics.Add("2024-01-31 10:00:00");
        statistics.Add("2024-02-01");
        var summary = statistics.Finish(ProfileReader.SmallBars);
        await Assert.That(summary.Kind is AxisKind.Time).IsEqualTo(isTime);
        await Assert.That(summary.Minimum).IsEqualTo("2024-01-31 10:00:00");
    }

    /// <summary>The queries behind a value and a hint return the described rows.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(nameof(Sources))]
    public async Task OpensTheRows(string adapter)
    {
        await using var scope = await ChartScope.OpenAsync(adapter);
        const int sameCity = 107;
        const int sameDay = 3;
        await scope.StoreAsync(Table, Columns, FewRows, Row);
        var target = ProfileTarget.Of(scope.Session, await scope.Session.DescribeAsync(await scope.FindAsync(Table), default));
        await Assert.That(await CountAsync(target.RowsWithSql("city", "city 1"))).IsEqualTo(sameCity);
        await Assert.That(await CountAsync(target.RowsWithSql("city", null))).IsEqualTo(FewRows / Gap);
        await Assert.That(await CountAsync(target.RowsWithSql("day", new DateTime(2024, 1, 2, 0, 0, 0, DateTimeKind.Unspecified)))).IsEqualTo(sameDay);
        await Assert.That(await CountAsync(target.RepeatedSql("city"))).IsEqualTo(Cities);
        await Assert.That(await CountAsync(target.OutsideSql("amount", -UnusualRow, UnusualRow + Fraction))).IsEqualTo(1);

        async Task<int> CountAsync(string sql)
        {
            var count = 0;
            await foreach (var _ in ChartSource.ReadAsync(scope.Session, sql, default))
            {
                count++;
            }

            return count;
        }
    }

    /// <summary>All rows of any query can be described, also with a comment at the end, sorted rows and columns with the same name.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(nameof(Sources))]
    public async Task DescribesEveryQuery(string adapter)
    {
        await using var scope = await ChartScope.OpenAsync(adapter);
        await scope.StoreAsync(Table, Columns, FewRows, Row);
        const string same = $"SELECT a.id, b.id FROM {Table} AS a JOIN {Table} AS b ON a.id = b.id";
        (string Sql, string[] Names)[] queries = [($"SELECT id, city FROM {Table} ORDER BY city; -- every row;", ["id", "city"]), (same, ["id", "id"])];
        foreach (var (sql, names) in queries)
        {
            var target = ProfileTarget.Of(scope.Session, sql, ChartRows.Of(names, 1, static _ => [1L, 1L]), true);
            var sample = await ProfileReader.ReadSampleAsync(target, default);
            var all = await ProfileReader.ReadAllAsync(target, sample, null, default);
            await Assert.That(all.Length).IsEqualTo(names.Length);
            await Assert.That($"{all[0].Rows} {all[0].Distinct}").IsEqualTo($"{FewRows} {FewRows}");
            await Assert.That($"{all[1].Name} {all[1].Rows}").IsEqualTo($"{names[1]} {FewRows}");
        }
    }

    /// <summary>A value of a column with a short real type finds its own rows.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(nameof(Sources))]
    public async Task FindsShortNumbers(string adapter)
    {
        await using var scope = await ChartScope.OpenAsync(adapter);
        _ = await scope.Session.ExecuteAsync($"CREATE TABLE {Table} (n {(adapter is Servers.MySql ? "FLOAT" : "REAL")}); INSERT INTO {Table} VALUES (1.1), (1.1), (2.7)", default);
        var target = ProfileTarget.Of(scope.Session, await scope.Session.DescribeAsync(await scope.FindAsync(Table), default));
        var column = (await ProfileReader.ReadSampleAsync(target, default))[0];
        var found = 0L;
        await foreach (var _ in ChartSource.ReadAsync(scope.Session, target.RowsWithSql(column.Name, column.Top[0].Value), default))
        {
            found++;
        }

        await Assert.That(found).IsEqualTo(column.Top[0].Count);
    }

    /// <summary>Limits of any size become a valid query.</summary>
    /// <param name="low">Smallest usual value.</param>
    /// <param name="high">Largest usual value.</param>
    /// <param name="expected">Rows outside of the limits.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(-1e200, 1e200, 0)]
    [Arguments(-1e-40, 1e-40, 1)]
    [Arguments(0, 1.5, 0)]
    public async Task WritesEveryLimit(double low, double high, int expected)
    {
        await using var scope = await ChartScope.OpenAsync(ChartScope.Engine);
        _ = await scope.Session.ExecuteAsync($"CREATE TABLE {Table} (n DOUBLE); INSERT INTO {Table} VALUES (1.0), (0.0)", default);
        var target = ProfileTarget.Of(scope.Session, await scope.Session.DescribeAsync(await scope.FindAsync(Table), default));
        var found = 0;
        await foreach (var _ in ChartSource.ReadAsync(scope.Session, target.OutsideSql("n", low, high), default))
        {
            found++;
        }

        await Assert.That(found).IsEqualTo(expected);
    }

    /// <summary>Large numbers that differ only in their last digit are different values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SeparatesLargeNumbers()
    {
        const int expected = 2;
        var day = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Unspecified);
        object[] first = [12_345_678_901_234_567_890.12M, ulong.MaxValue, Int128.MaxValue, day];
        object[] second = [12_345_678_901_234_567_890.13M, ulong.MaxValue - 1, Int128.MaxValue - 1, day.AddTicks(1)];
        for (var index = 0; index < first.Length; index++)
        {
            var statistics = new ColumnStatistics("n", string.Empty);
            statistics.Add(first[index]);
            statistics.Add(second[index]);
            statistics.Add(first[index]);
            await Assert.That(statistics.Finish(ProfileReader.SmallBars).Distinct).IsEqualTo(expected);
        }

        var same = new ColumnStatistics("n", string.Empty);
        same.Add(1.0M);
        same.Add(1.00M);
        await Assert.That(same.Finish(ProfileReader.SmallBars).Distinct).IsEqualTo(1);
    }

    /// <summary>A number with more digits than .NET types have is still a number, for example the largest one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WideNumbersAreNumbers()
    {
        const string wide = "1234567890123456789012345678.0123456789";
        var statistics = new ColumnStatistics("n", "decimal(38,10)");
        statistics.Add(decimal.One);
        statistics.Add(ExactDecimal.Parse(wide));
        statistics.Add(ExactDecimal.Parse($"-{wide}"));
        var summary = statistics.Finish(ProfileReader.SmallBars);
        await Assert.That(summary.Kind).IsEqualTo(AxisKind.Number);
        await Assert.That($"{summary.Minimum} {summary.Maximum}").IsEqualTo($"-{wide} {wide}");
    }

    /// <summary>A column with numbers, dates and texts has no smallest and no largest value.</summary>
    /// <param name="first">First value.</param>
    /// <param name="second">Second value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(7, "text")]
    [Arguments("text", 7)]
    [Arguments(7, true)]
    public async Task MixedValuesHaveNoRange(object first, object second)
    {
        var statistics = new ColumnStatistics("extra", "sql_variant");
        statistics.Add(first);
        statistics.Add(second);
        var summary = statistics.Finish(ProfileReader.SmallBars);
        await Assert.That(summary.Distinct).IsEqualTo(summary.Filled);
        await Assert.That(summary.Minimum ?? summary.Maximum).IsNull();
        await Assert.That(ProfileText.Line(summary)).IsEqualTo("100% filled \u00b7 2 different");
    }

    /// <summary>A first look at a large table never claims to know every row, and its texts are short.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NamesTheSample()
    {
        await using var scope = await ChartScope.OpenAsync(ChartScope.Engine);
        _ = await scope.Session.ExecuteAsync($"CREATE TABLE {Table} AS SELECT i AS id, sin(i) * 100 AS wave FROM range({Rows}) t(i)", default);
        var target = ProfileTarget.Of(scope.Session, await scope.Session.DescribeAsync(await scope.FindAsync(Table), default));
        var sample = await ProfileReader.ReadSampleAsync(target, default);
        await Assert.That(ProfileText.Scope(sample[0])).IsEqualTo("From an even sample of 10,000 rows.");
        await Assert.That(QualityHint.Find(sample[0])[0].Text).IsEqualTo("Every value of the sample is different");
        await Assert.That(ProfileText.Line(sample[1]).Length).IsLessThan(LongestLine);
        var all = await ProfileReader.ReadAllAsync(target, sample, null, default);
        await Assert.That(QualityHint.Find(all[0])[0].Text).DoesNotContain("sample");
        await Assert.That(ProfileText.Scope(all[0])).IsEqualTo("From an even sample of 10,000 rows.");
        await Assert.That(QualityHint.Find(new("a", string.Empty, Rows) { Filled = 1 })[0].Text).IsEqualTo("Empty in >99% of the rows");
    }

    /// <summary>A table without rows has no shares, and one row is not called all rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DescribesFewRows()
    {
        var empty = new ColumnSummary("a", string.Empty, 0);
        await Assert.That($"{ProfileText.All(0)}, {ProfileText.Line(empty)}, {ProfileText.Facts(empty).Count}").IsEqualTo("No rows, No values, 1");
        var one = new ColumnSummary("a", string.Empty, 1) { Filled = 1, Sampled = 1 };
        await Assert.That($"{ProfileText.All(1)}, {ProfileText.Line(one)}, {ProfileText.Scope(one)}").IsEqualTo("1 row, 100% filled, From 1 row.");
        await Assert.That(ProfileText.All(FewRows)).IsEqualTo("All 1,000 rows");
    }

    /// <summary>The smallest and the largest number are written like the average between them, with every digit.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NumbersLookAlike()
    {
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
        var column = new ColumnSummary("a", string.Empty, FewRows) { Filled = FewRows, Sampled = FewRows, Kind = AxisKind.Number, Minimum = "-1000.25", Maximum = "3744000", Average = FewRows };
        var facts = string.Join(' ', ProfileText.Facts(column));
        await Assert.That(facts).Contains("(Smallest, -1,000.25)");
        await Assert.That(facts).Contains("(Largest, 3,744,000)");
        await Assert.That(ProfileText.Line(column)).Contains("3,744,000");
        await Assert.That(string.Join(' ', ProfileText.Facts(column with { Kind = AxisKind.Category, Maximum = "3744" }))).Contains("(Largest, 3744)");
    }

    /// <summary>Each of a few whole numbers has a bar of its own.</summary>
    /// <param name="first">Number of the first row.</param>
    /// <param name="factor">Distance between the numbers.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1, 1)]
    [Arguments(3, 1)]
    [Arguments(7, 1)]
    [Arguments(0.7, 0.1)]
    public async Task CountsSmallNumbers(double first, double factor)
    {
        const int different = 8;
        var statistics = new ColumnStatistics("store", string.Empty);
        for (var row = 0; row < different * different; row++)
        {
            statistics.Add(Math.Round((first + (row % different)) * factor, 1));
        }

        var counts = Array.ConvertAll(statistics.Finish(ProfileReader.SmallBars).Histogram!.Series[0].Points, static point => (int)point.Y);
        await Assert.That(string.Join(' ', Array.FindAll(counts, static count => count != 0))).IsEqualTo(string.Join(' ', Enumerable.Repeat(different, different)));
    }

    /// <summary>The middle of all rows is exact for a small table and never comes from the first rows of a large one.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(nameof(Sources))]
    public async Task FindsTheMiddle(string adapter)
    {
        await using var scope = await ChartScope.OpenAsync(adapter);
        var start = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Unspecified);
        const double tolerance = 0.5;
        const double half = (Gap - 1) / 2D;
        const double middle = (Rows + 1) / 2D;
        const double quarter = (middle + 1) / 2D;
        await scope.StoreAsync(Table, [("id", typeof(long)), ("day", typeof(DateTime))], Rows, row => [(long)row + 1, start.AddMinutes(row)]);
        var target = ProfileTarget.Of(scope.Session, await scope.Session.DescribeAsync(await scope.FindAsync(Table), default));
        var sample = await ProfileReader.ReadSampleAsync(target, default);
        var all = await ProfileReader.ReadAllAsync(target, sample, null, default);
        await Assert.That(all[0].Quartiles!.Value.Median).IsEqualTo(middle).Within(tolerance);
        await Assert.That(all[0].Quartiles!.Value.Lower).IsEqualTo(quarter).Within(tolerance);

        // SQLite keeps times as text, which has no middle.
        var middleTime = ProfileText.Facts(all[1]).Find(static fact => fact.Name == "Middle value").Value ?? string.Empty;
        await Assert.That(middleTime).Contains(adapter is Servers.Sqlite ? string.Empty : "2024-01-05 03:59");
        var statistics = new ColumnStatistics("id", string.Empty);
        for (var row = 0; row < ProfileReader.SampleRows; row++)
        {
            statistics.Add((long)(row % Gap));
        }

        await Assert.That(statistics.Finish(ProfileReader.SmallBars).Quartiles!.Value.Median).IsEqualTo(half);
    }

    /// <summary>A number of different values that the source estimates says so, and is never below the values that were counted.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(nameof(Sources))]
    public async Task TellsAnEstimate(string adapter)
    {
        const int devices = 500;
        await using var scope = await ChartScope.OpenAsync(adapter);
        await scope.StoreAsync(Table, [("device", typeof(long))], Rows, static row => [(long)row % devices]);
        var target = ProfileTarget.Of(scope.Session, await scope.Session.DescribeAsync(await scope.FindAsync(Table), default));
        var all = await ProfileReader.ReadAllAsync(target, await ProfileReader.ReadSampleAsync(target, default), null, default);
        await Assert.That(ProfileText.Distinct(all[0])).IsEqualTo(target.IsEngine ? "About 500" : "500");
    }

    /// <summary>Reading every value never replaces an exact number of the source by an estimate.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeepsExactNumbers()
    {
        const double middle = (Rows - 1) / 2D;
        const long different = Rows - 1;
        var exact = new ColumnSummary("id", string.Empty, Rows) { Filled = Rows, Distinct = Rows, Quartiles = (1, middle, Rows) };
        var read = exact with { Sampled = Rows, Distinct = different, IsDistinctEstimate = true, Quartiles = (0, 0, 0), IsQuartileEstimate = true };
        var refined = read.Refine(exact);
        await Assert.That(refined.Sampled).IsEqualTo(Rows);
        await Assert.That(refined.Distinct).IsEqualTo(Rows);
        await Assert.That(refined.IsDistinctEstimate || refined.IsQuartileEstimate).IsFalse();
        await Assert.That(refined.Quartiles!.Value.Median).IsEqualTo(middle);
        await Assert.That(read.Refine(exact with { IsPart = true }).Distinct).IsEqualTo(different);
        await Assert.That(read.Refine(exact with { Rows = Rows + 1 }).Distinct).IsEqualTo(different);
    }

    /// <summary>One million different values need little memory and give a good estimate.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [NotInParallel]
    public async Task KeepsMemoryBounded()
    {
        const int count = 1_000_000;
        const int fewest = 950_000;
        const int fewestBars = 10;
        const long largestGrowth = 2_000_000;
        const int attempts = 5;
        const int middle = attempts / 2;
        var statistics = new ColumnStatistics[attempts];
        var used = new long[attempts];
        for (var attempt = 0; attempt < attempts; attempt++)
        {
            // Every attempt keeps its values, so none of them is released during the next one.
            var before = GC.GetTotalMemory(true);
            statistics[attempt] = new("id", string.Empty);
            for (var index = 0; index < count; index++)
            {
                statistics[attempt].Add((long)index);
            }

            used[attempt] = GC.GetTotalMemory(true) - before;
        }

        // The memory belongs to the whole process, and work that another test left behind can change one attempt. The middle one counts.
        Array.Sort(used);
        var summary = statistics[^1].Finish(ProfileReader.SmallBars);
        await Assert.That(used[middle]).IsLessThan(largestGrowth);
        await Assert.That(summary.Distinct!.Value).IsBetween(fewest, count);
        await Assert.That(summary.IsDistinctEstimate).IsTrue();
        var bars = summary.Histogram!.Series[0].Points;
        await Assert.That(bars.Length).IsBetween(fewestBars, ProfileReader.SmallBars + 1);
        var total = 0D;
        foreach (var bar in bars)
        {
            total += bar.Y;
        }

        await Assert.That(total).IsEqualTo(count);
    }

    /// <summary>Creates a row.</summary>
    /// <param name="index">Position.</param>
    /// <returns>Values with a few problems.</returns>
    private static object?[] Row(int index) =>
    [
        (long)index,
        (index + 1) % Gap == 0 ? null : $"city {index % Cities}",
        index == UnusualRow ? Unusual : (index % Amounts) + Fraction,
        new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Unspecified).AddDays(index % Days),
        (index % Codes).ToString(System.Globalization.CultureInfo.InvariantCulture),
        null,
        1,
    ];

    /// <summary>Writes the numbers of a column.</summary>
    /// <param name="columns">Summaries.</param>
    /// <param name="name">Column name.</param>
    /// <returns>Rows, filled rows, smallest and largest value.</returns>
    private static string Describe(ColumnSummary[] columns, string name)
    {
        var column = Array.Find(columns, entry => entry.Name == name)!;
        return $"{column.Rows} {column.Filled} {column.Minimum} {column.Maximum}";
    }
}
