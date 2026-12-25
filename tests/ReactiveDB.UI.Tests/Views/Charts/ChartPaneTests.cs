// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Charts;
using ReactiveDB.UI.Data.Results;
using ReactiveDB.UI.Features;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Shell;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Charts;

namespace ReactiveDB.UI.Tests.Views.Charts;

/// <summary>Checks the chart of a query result.</summary>
public sealed class ChartPaneTests
{
    /// <summary>Column with the numbers.</summary>
    private const string Total = "total";

    /// <summary>Query with a text and a number.</summary>
    private const string Cities = "SELECT * FROM (VALUES ('Oslo', 3), ('Rome', 9), ('Lima', 5)) AS t(city, total) ORDER BY total DESC";

    /// <summary>Smallest picture with content.</summary>
    private const int SmallestPicture = 2000;

    /// <summary>Largest time of one drawing.</summary>
    private const double LongestDrawing = 1500;

    /// <summary>The chart appears without questions, and the arrow keys read its values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task KeysReadValues() => Interface.RunAsync(static async view =>
    {
        var session = await ChartWindow.OpenAsync(view);
        _ = await ChartWindow.QueryAsync(view, session, Cities);
        var pane = ChartWindow.Choose<ChartPane>(view, ChartsFeature.ChartTitle);
        await Interface.UntilAsync(() => pane.View.Model is not null);
        await Assert.That(pane.Settings!.Kind).IsEqualTo(ChartKind.Bar);
        await Assert.That(pane.Settings.X).IsEqualTo("city");
        _ = pane.View.Focus(NavigationMethod.Tab);
        Interface.Press(view, PhysicalKey.ArrowRight);
        await Assert.That(pane.View.SelectionText).Contains("Rome");
        Interface.Press(view, PhysicalKey.End);
        await Assert.That(pane.View.SelectionText).Contains("Oslo");
        await Assert.That(ControlAutomationPeer.CreatePeerForElement(pane.View).GetName()).Contains(Total);
        await Assert.That(LayoutCheck.Problems(view)).IsEmpty();
    });

    /// <summary>The arrow keys follow the bars, which lie below each other.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ArrowsFollowBars() => Interface.RunAsync(static async view =>
    {
        const string last = "Lima";
        const string visits = "visits";
        var session = await ChartWindow.OpenAsync(view);
        _ = await ChartWindow.QueryAsync(view, session, $"SELECT *, total * 2 AS {visits} FROM ({Cities}) AS c ORDER BY total DESC");
        var pane = ChartWindow.Choose<ChartPane>(view, ChartsFeature.ChartTitle);
        await Interface.UntilAsync(() => pane.View.Model is not null);
        await pane.ApplyAsync(pane.Settings! with { Kind = ChartKind.HorizontalBar, Values = [Total] });
        _ = pane.View.Focus(NavigationMethod.Tab);
        Interface.Press(view, PhysicalKey.ArrowDown);
        await Assert.That(pane.View.SelectionText).Contains("Rome");
        Interface.Press(view, PhysicalKey.ArrowDown);
        await Assert.That(pane.View.SelectionText).Contains(last);
        await pane.ApplyAsync(pane.Settings with { Values = [Total, visits] });
        Interface.Press(view, PhysicalKey.Home);
        Interface.Press(view, PhysicalKey.ArrowDown);
        await Assert.That(pane.View.SelectionText).Contains(last);
        Interface.Press(view, PhysicalKey.ArrowRight);
        await Assert.That(pane.View.SelectionText).Contains(last);
        await Assert.That(pane.View.SelectionText).Contains(visits);
    });

    /// <summary>A name with an underscore is complete, because one underscore marks an access key.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ShowsCompleteNames() => Interface.RunAsync(static async view =>
    {
        const string name = "total_sales";
        var session = await ChartWindow.OpenAsync(view);
        _ = await ChartWindow.QueryAsync(view, session, $"SELECT 'Oslo' AS city, 3 AS {name}");
        var pane = ChartWindow.Choose<ChartPane>(view, ChartsFeature.ChartTitle);
        await Interface.UntilAsync(() => pane.View.Model is not null);
        var check = Interface.Find<CheckBox>(view, static box => Interface.NameOf(box) == name);
        await Assert.That(ControlAutomationPeer.CreatePeerForElement(check).GetName()).IsEqualTo(name);
        await Assert.That(check.Content as string).IsEqualTo("total__sales");
    });

    /// <summary>The options of a very wide result name their limit.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OffersTheFirstColumns() => Interface.RunAsync(static async view =>
    {
        var session = await ChartWindow.OpenAsync(view);
        var names = new List<string>();
        for (var index = 0; index <= ChartProbe.Columns; index++)
        {
            names.Add($"{index} AS c{index}");
        }

        _ = await ChartWindow.QueryAsync(view, session, $"SELECT {string.Join(", ", names)}");
        var pane = ChartWindow.Choose<ChartPane>(view, ChartsFeature.ChartTitle);
        await Interface.UntilAsync(() => pane.View.Model is not null);
        var note = Interface.Find<TextBlock>(view, static text => text.Text?.StartsWith("Offers", StringComparison.Ordinal) == true);
        await Assert.That(note.Text).StartsWith("Offers the first 200 of 201 columns.");
    });

    /// <summary>The pointer never selects a value that a zoom has hidden.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SelectsVisibleValues() => Interface.RunAsync(static async view =>
    {
        const int half = 20;
        const int edge = 45;
        var session = await ChartWindow.OpenAsync(view);
        _ = await ChartWindow.QueryAsync(view, session, "SELECT range AS position, range * 2 AS height FROM range(40)");
        var pane = ChartWindow.Choose<ChartPane>(view, ChartsFeature.ChartTitle);
        await Interface.UntilAsync(() => pane.View.Model is not null);
        var window = TopLevel.GetTopLevel(view)!;
        var place = pane.View.TranslatePoint(new(edge, pane.View.Bounds.Center.Y - pane.View.Bounds.Y), window)!.Value;
        window.MouseMove(place);
        await Assert.That(pane.View.SelectionText).IsNotEmpty();
        pane.View.Zoom(new(half - 1 + (1D / half), half + half));
        await Assert.That(pane.View.SelectionText).IsEmpty();
        window.MouseMove(place + new Point(1, 0));
        await Assert.That(pane.View.SelectionText).StartsWith($"{half}");
    });

    /// <summary>A dot at the end of the axis is complete, also in a very low chart.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DrawsCompleteDots() => Interface.RunAsync(static async view =>
    {
        const double width = 300;
        const double low = 80;
        const double dot = 6;
        var session = await ChartWindow.OpenAsync(view);
        _ = await ChartWindow.QueryAsync(view, session, "SELECT range AS position, range * 2 AS height FROM range(40)");
        var pane = ChartWindow.Choose<ChartPane>(view, ChartsFeature.ChartTitle);
        await Interface.UntilAsync(() => pane.View.Model is not null);
        foreach (var height in (double[])[low, width])
        {
            var plot = new ChartLayout(pane.View.Model!, new(new(width, height))).Plot;
            await Assert.That(plot.X).IsGreaterThanOrEqualTo(dot);
            await Assert.That(plot.Right).IsLessThanOrEqualTo(width - dot);
        }
    });

    /// <summary>Changed settings stay when the query runs again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SettingsSurviveAnotherRun() => Interface.RunAsync(static async view =>
    {
        var session = await ChartWindow.OpenAsync(view);
        var editor = await ChartWindow.QueryAsync(view, session, Cities);
        var pane = ChartWindow.Choose<ChartPane>(view, ChartsFeature.ChartTitle);
        await Interface.UntilAsync(() => pane.View.Model is not null);
        await pane.ApplyAsync(pane.Settings! with { Kind = ChartKind.Pie });
        await ChartWindow.RunAsync(view, editor);
        var next = Interface.Find<ChartPane>(view, static control => control.IsEffectivelyVisible);
        await Interface.UntilAsync(() => next.View.Model is not null);
        await Assert.That(next.Settings!.Kind).IsEqualTo(ChartKind.Pie);
    });

    /// <summary>The same chart shows the rows of a repeated query, with the present settings and the visible part.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RepeatedQueryKeepsTheView() => Interface.RunAsync(static async view =>
    {
        const int half = 20;
        var session = await ChartWindow.OpenAsync(view);
        _ = await session.ExecuteAsync("CREATE TABLE points AS SELECT range AS position, range * 2 AS height FROM range(40)", CancellationToken.None);
        var editor = await ChartWindow.QueryAsync(view, session, "SELECT position, height FROM points");
        var pane = ChartWindow.Choose<ChartPane>(view, ChartsFeature.ChartTitle);
        await Interface.UntilAsync(() => pane.View.Model is not null);
        await pane.ApplyAsync(pane.Settings! with { Kind = ChartKind.Area });
        pane.View.Zoom(new(half, half + half));
        var range = pane.View.Range;
        var list = Interface.Find<ComboBox>(pane, static box => box is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true });
        await Assert.That(list.Focus()).IsTrue();
        var model = pane.View.Model;
        Interface.Find<ToggleSwitch>(editor).IsChecked = true;
        _ = await session.ExecuteAsync("INSERT INTO points VALUES (30, 500)", CancellationToken.None);
        await Interface.UntilAsync(() => !ReferenceEquals(pane.View.Model, model));
        await Assert.That(Interface.Find<ChartPane>(view, static control => control.IsEffectivelyVisible)).IsSameReferenceAs(pane);
        await Assert.That(pane.Settings!.Kind).IsEqualTo(ChartKind.Area);
        await Assert.That(range).IsNotNull();
        await Assert.That(pane.View.Range).IsEqualTo(range);
        await Assert.That(list.IsFocused).IsTrue();
    });

    /// <summary>All rows are not read once more after the user has stopped the read, although the rows have changed meanwhile.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task StoppedReadIsNotRepeated() => Interface.RunAsync(static async view =>
    {
        var names = new ColumnNames();
        names.Set(["number", "height"]);
        using var received = new RowList(names.Current);
        received.Replace([[0L, 1L]]);
        TaskCompletionSource? gate = null;
        var reads = 0;
        await using var session = new ScriptSession(sql => [new(sql, new(names, ReadAsync()), 0)]);
        var pane = ChartPane.Create(view.Shell, Changed(), new());
        _ = view.Shell.Pages.Open("chart", () => new FakePage("chart") { Content = pane });
        await Interface.UntilAsync(() => pane.View.Model is not null);
        var model = pane.View.Model;
        Interface.Click(pane, "Use all rows");
        await Interface.UntilAsync(() => !ReferenceEquals(pane.View.Model, model));

        model = pane.View.Model;
        var earlier = Volatile.Read(ref reads);
        gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        pane.Update(Changed());
        await Interface.UntilAsync(() => Volatile.Read(ref reads) > earlier);
        pane.Update(Changed());
        await Assert.That(pane.View.Focus()).IsTrue();
        var line = Interface.Find<WorkLine>(pane);
        Interface.Press(view, PhysicalKey.Escape);
        await Interface.UntilAsync(() => line.Text == "Canceled.");
        Interface.Draw();
        await Assert.That(line.IsBusy).IsFalse();
        await Assert.That(pane.View.Model).IsSameReferenceAs(model);

        // The chart follows the next change.
        gate = null;
        pane.Update(Changed());
        await Interface.UntilAsync(() => !ReferenceEquals(pane.View.Model, model));
        pane.Dispose();

        ResultContext Changed() => new(session, "SELECT number, height FROM points", received, names) { IsTruncated = true };

        async IAsyncEnumerable<object?[]> ReadAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            _ = Interlocked.Increment(ref reads);
            await (gate?.Task ?? Task.CompletedTask).WaitAsync(cancellationToken);
            yield return [0L, 1L];
            yield return [1L, 0L];
        }
    });

    /// <summary>The chart is saved as a picture and as a drawing with text.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SavesPictures() => Interface.RunAsync(static async view =>
    {
        using var folder = new TemporaryDirectory();
        var session = await ChartWindow.OpenAsync(view);
        _ = await ChartWindow.QueryAsync(view, session, Cities);
        var pane = ChartWindow.Choose<ChartPane>(view, ChartsFeature.ChartTitle);
        await Interface.UntilAsync(() => pane.View.Model is not null);
        var picture = Path.Combine(folder.Path, "chart.png");
        var drawing = Path.Combine(folder.Path, "chart.svg");
        await pane.SaveAsync(picture);
        await pane.SaveAsync(drawing);
        await Assert.That(await File.ReadAllBytesAsync(picture)).Count().IsGreaterThan(SmallestPicture);
        using var bitmap = new Bitmap(picture);
        await Assert.That(bitmap.PixelSize.Width).IsGreaterThan((int)pane.View.Bounds.Width);
        var text = await File.ReadAllTextAsync(drawing);
        await Assert.That(text).StartsWith("<svg").Or.StartsWith("<?xml");
        await Assert.That(text).Contains(">Rome<");
        await pane.CopyAsync();
        await Assert.That(view.Shell.Work.Latest.Value.Text).IsEqualTo("Chart copied as a picture.");
    });

    /// <summary>A million rows are read again without keeping them, and every zoom stays quick.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [NotInParallel]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DrawsMillionRows() => Interface.RunAsync(static async view =>
    {
        const int rows = 1_000_000;
        const long largestGrowth = 60_000_000;
        var session = await ChartWindow.OpenAsync(view);
        _ = await ChartWindow.QueryAsync(view, session, $"SELECT range AS position, (range * 7919) % 1000 AS height FROM range({rows})");
        var pane = ChartWindow.Choose<ChartPane>(view, ChartsFeature.ChartTitle);
        await Interface.UntilAsync(() => pane.View.Model is not null);
        await pane.ApplyAsync(new(ChartKind.Line, "position", ["height"]));
        var before = GC.GetTotalMemory(true);
        Interface.Click(view, "Use all rows");
        await Interface.UntilAsync(() => pane.View.Model is { Rows: rows });
        var growth = GC.GetTotalMemory(true) - before;
        await Assert.That(growth).IsLessThan(largestGrowth);
        await Assert.That(pane.View.Model!.IsCondensed).IsTrue();
        _ = pane.View.Focus(NavigationMethod.Tab);
        var started = Stopwatch.GetTimestamp();
        Interface.Press(view, PhysicalKey.ArrowRight);
        Interface.Press(view, PhysicalKey.Equal);
        await Assert.That(Stopwatch.GetElapsedTime(started).TotalMilliseconds).IsLessThan(LongestDrawing);
        await Interface.UntilAsync(() => pane.View.Range is not null && pane.View.Model is { IsEmpty: false });
        Interface.Press(view, PhysicalKey.Escape);
        Interface.Press(view, PhysicalKey.Digit0);
        await Interface.UntilAsync(() => pane.View.Range is null);
    });

    /// <summary>A stopped or failed read of all rows keeps the first chart, tells about its rows and can be started again.</summary>
    /// <param name="isMissing">Whether the table is gone, so that the read fails.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task KeepsTheChartAfterAProblem(bool isMissing) => Interface.RunAsync(async view =>
    {
        const string all = "Use all rows";
        var session = await ChartWindow.OpenAsync(view);
        _ = await session.ExecuteAsync("CREATE TABLE t AS SELECT range AS n, range % 10 AS height FROM range(4000)", default);
        _ = await ChartWindow.QueryAsync(view, session, isMissing ? "SELECT * FROM t" : "SELECT range AS n, range % 10 AS height FROM range(9000000)");
        var pane = ChartWindow.Choose<ChartPane>(view, ChartsFeature.ChartTitle);
        await Interface.UntilAsync(() => pane.View.Model is not null);
        var first = pane.View.Model;
        if (isMissing)
        {
            _ = await session.ExecuteAsync("DROP TABLE t", default);
        }

        Interface.Click(view, all);
        if (!isMissing)
        {
            // The button is gone, so the key arrives only when the keyboard moved to the chart.
            await Assert.That(Shows(pane, all)).IsFalse();
            Interface.Press(view, PhysicalKey.Escape);
        }

        await Interface.UntilAsync(() => Shows(pane, all));
        await Assert.That(ReferenceEquals(pane.View.Model, first)).IsTrue();
    });

    /// <summary>The chart and its settings fit into every window.</summary>
    /// <param name="width">Window width.</param>
    /// <param name="height">Window height.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(640, 420)]
    [Arguments(1024, 700)]
    [Arguments(1920, 1080)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FitsTheWindow(int width, int height) => Interface.RunAsync(async view =>
    {
        Interface.Resize(view, width, height);
        var session = await ChartWindow.OpenAsync(view);
        _ = await ChartWindow.QueryAsync(view, session, Cities);
        var pane = ChartWindow.Choose<ChartPane>(view, ChartsFeature.ChartTitle);
        await Interface.UntilAsync(() => pane.View.Model is not null);
        await Assert.That(string.Join('\n', LayoutCheck.Problems(view))).IsEmpty();

        // The chart must not cover the buttons above it.
        await Assert.That(pane.View.Bounds.Height).IsLessThanOrEqualTo(pane.Bounds.Height - pane.View.Bounds.Y);
        var summary = ChartWindow.Choose<ProfileView>(view, ChartsFeature.SummaryTitle);
        await Interface.UntilAsync(() => summary is { IsBusy: false, Columns.Count: > 1 });
        await Assert.That(string.Join('\n', LayoutCheck.Problems(view))).IsEmpty();
        var plan = ChartWindow.Choose<PlanView>(view, ChartsFeature.PlanTitle);
        await Interface.UntilAsync(() => plan is { IsBusy: false, Plan: not null });
        await Assert.That(string.Join('\n', LayoutCheck.Problems(view))).IsEmpty();
    });

    /// <summary>Determines whether a button is visible.</summary>
    /// <param name="pane">Chart.</param>
    /// <param name="name">Name of the button.</param>
    /// <returns>Whether a person can click it.</returns>
    private static bool Shows(ChartPane pane, string name)
    {
        foreach (var visual in pane.GetVisualDescendants())
        {
            if (visual is Button { IsEffectivelyVisible: true } button && Interface.NameOf(button) == name)
            {
                return true;
            }
        }

        return false;
    }
}
