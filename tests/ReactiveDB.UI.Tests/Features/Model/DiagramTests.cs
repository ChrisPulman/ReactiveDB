// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Text;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Features;
using ReactiveDB.UI.Features.Model;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Design;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Data.Model;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Model;

namespace ReactiveDB.UI.Tests.Features.Model;

/// <summary>Checks diagrams with real sources and real input.</summary>
public sealed class DiagramTests
{
    /// <summary>Table that refers to others and is referred to.</summary>
    private const string Orders = "orders";

    /// <summary>Table that orders refer to.</summary>
    private const string Customers = "customers";

    /// <summary>Another table that orders refer to.</summary>
    private const string Stores = "stores";

    /// <summary>Table that refers to another one in every source.</summary>
    private const string People = "people";

    /// <summary>Tables that are related to orders.</summary>
    private const string Around = "customers,order_lines,orders,stores";

    /// <summary>Tables of the large source.</summary>
    private const int ManyTables = 1000;

    /// <summary>Frames in one measurement.</summary>
    private const int Frames = 30;

    /// <summary>Position of the median frame.</summary>
    private const int MiddleFrame = Frames / 2;

    /// <summary>Tables of the sample.</summary>
    private const int SampleTables = 6;

    /// <summary>Distance of a moved table.</summary>
    private static readonly Point Movement = new(40, 60);

    /// <summary>Longest typical frame on a slow build machine without optimized code.</summary>
    private static readonly TimeSpan FrameLimit = TimeSpan.FromMilliseconds(150);

    /// <summary>The diagram opens from the menu of a source, is used with the keyboard, and opens a table.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task KeyboardReachesEverything() => Interface.RunAsync(static async view =>
    {
        var pane = await DiagramProbe.OpenSampleAsync(view);
        var canvas = pane.Canvas;
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(canvas);
        await Assert.That(canvas.Scene!.Boxes.Count).IsEqualTo(SampleTables);
        Interface.Press(view, PhysicalKey.F, RawInputModifiers.Control);
        Interface.Type(view, "orders");
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That(canvas.Selected?.Title).IsEqualTo(Orders);
        Interface.Press(view, PhysicalKey.Escape);
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(canvas);
        Interface.Press(view, PhysicalKey.ArrowLeft);
        await Assert.That(canvas.Selected?.Title).IsNotEqualTo(Orders);
        Interface.Press(view, PhysicalKey.ArrowRight);
        var before = canvas.Selected!.Position;
        Interface.Press(view, PhysicalKey.ArrowDown, RawInputModifiers.Shift);
        await Assert.That(canvas.Selected.Position.Y).IsGreaterThan(before.Y);
        var zoom = canvas.Zoom;
        Interface.Press(view, PhysicalKey.Equal, RawInputModifiers.Shift);
        await Assert.That(canvas.Zoom).IsGreaterThan(zoom);
        Interface.Press(view, PhysicalKey.Digit0);
        await Assert.That(canvas.Zoom).IsEqualTo(1);
        var peer = ControlAutomationPeer.CreatePeerForElement(canvas);
        await Assert.That(peer.GetName()).Contains("Diagram of");
        canvas.Select(DiagramProbe.Find(canvas, Orders));
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => view.Shell.Pages.Current is not DiagramPage);
        await Assert.That(view.Shell.Pages.Current!.Item!.Name).IsEqualTo(Orders);
    });

    /// <summary>The relations of a table are a section of its page, and further tables can be added.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TableShowsItsRelations() => Interface.RunAsync(static async view =>
    {
        var shell = view.Shell;
        await shell.Commands.RunAsync(CommandIds.Sample);
        var session = shell.Sources.Items[0];
        await shell.Commands.RunAsync(ModelFeature.ShowDiagram, new(shell, session, new(CatalogKind.Table, Orders, "main"), null));
        var pane = await DiagramProbe.WaitAsync(view);
        await Assert.That(shell.Pages.Current).IsNotAssignableTo<DiagramPage>();
        await Assert.That(pane.Canvas.Selected?.Title).IsEqualTo(Orders);
        await Assert.That(DiagramProbe.Titles(pane.Canvas)).IsEqualTo(Around);
        pane.AddRelated(DiagramProbe.Find(pane.Canvas, "order_lines").Model.Item);
        await Interface.UntilAsync(() => DiagramProbe.Titles(pane.Canvas) is "customers,order_lines,orders,products,stores");
        pane.Hide(DiagramProbe.Find(pane.Canvas, "products").Model.Item);
        await Interface.UntilAsync(() => DiagramProbe.Titles(pane.Canvas) is Around);
    });

    /// <summary>A line drawn from a column to another table opens a reviewed change, which the source stores.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(ModelSources), nameof(ModelSources.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DrawnRelationIsStored(string adapter) => ModelSources.ShowAsync(adapter, ModelSources.Parents, static async (view, schema) =>
    {
        var pane = await DiagramProbe.OpenAsync(view, schema);
        var canvas = pane.Canvas;
        await Assert.That(canvas.Scene!.Lines).IsEmpty();
        var (people, groups) = (DiagramProbe.Find(canvas, People), DiagramProbe.Find(canvas, "groups_of_people"));
        var start = canvas.ToView(people.RowBounds(people.RowOf("group_id")).Center);
        var end = canvas.ToView(groups.RowBounds(groups.RowOf("id")).Center);
        DiagramProbe.Drag(canvas, start, end);
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        var layer = Interface.Find<DialogLayer>(view);
        await Assert.That(string.Join('\n', LayoutCheck.Problems(layer))).IsEmpty();
        await Assert.That(Interface.Find<TextBox>(layer, static box => box.IsReadOnly).Text).Contains("REFERENCES");
        Interface.Click(layer, "Create relation");
        await Interface.UntilAsync(() => canvas.Scene?.Lines.Count == 1);
        await Assert.That(view.Shell.Dialogs.IsOpen).IsFalse();
        await Assert.That(canvas.Scene!.Lines[0].From.Title).IsEqualTo(People);
    });

    /// <summary>A diagram shows what the user changed while it was hidden, and follows further changes while it is visible.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(ModelSources), nameof(ModelSources.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ReturnedDiagramsAreUpToDate(string adapter) => ModelSources.ShowAsync(adapter, ModelSources.Parents, static async (view, schema) =>
    {
        var pane = await DiagramProbe.OpenAsync(view, schema);
        var (session, page) = (pane.Subject.Session, view.Shell.Pages.Current!);
        var people = DiagramProbe.Find(pane.Canvas, People).Model;
        await view.Shell.OpenAsync(session, people.Item);
        await Assert.That(view.Shell.Pages.Current).IsNotSameReferenceAs(page);
        _ = await session.ExecuteAsync(ServerSql.For(session.Adapter, "ALTER TABLE people ADD COLUMN age INTEGER"), CancellationToken.None);
        await view.Shell.RefreshAsync(session);
        Interface.Press(view, PhysicalKey.Tab, RawInputModifiers.Control | RawInputModifiers.Shift);
        await Assert.That(view.Shell.Pages.Current).IsSameReferenceAs(page);
        await Interface.UntilAsync(() => Added() == 1);
        _ = await session.ExecuteAsync(ServerSql.For(session.Adapter, "ALTER TABLE people ADD COLUMN height INTEGER"), CancellationToken.None);
        await view.Shell.RefreshAsync(session);
        await Interface.UntilAsync(() => Added() > 1);
        _ = await session.ExecuteAsync(session.Adapter is Servers.SqlServer ? "EXEC sp_rename 'people', 'persons'" : "ALTER TABLE people RENAME TO persons", CancellationToken.None);
        await view.Shell.RefreshAsync(session);
        await Interface.UntilAsync(() => pane.Canvas.Scene is { } scene && DesignEdits.IndexOf(scene.Boxes, static box => box.Title == "persons") >= 0);

        int Added() => DiagramProbe.Find(pane.Canvas, People).Model.Columns.Count - people.Columns.Count;
    });

    /// <summary>A source that only allows reading has a diagram and scripts, but offers nothing that changes it.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(Servers), nameof(Servers.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ReadOnlySourcesOfferNoChanges(string adapter) => ModelSources.ShowReadOnlyAsync(adapter, static async (view, schema) =>
    {
        var pane = await DiagramProbe.OpenAsync(view, schema);
        var people = DiagramProbe.Find(pane.Canvas, People);
        await Assert.That(new DiagramActions(pane).CanRelate(people)).IsFalse();
        var target = new CommandTarget(view.Shell, pane.Subject.Session, people.Model.Item);
        var ready = new HashSet<string>();
        foreach (var command in view.Shell.Commands.All)
        {
            ready.UnionWith(command.IsReady(target) ? [command.Id] : []);
        }

        await Assert.That(ready).DoesNotContain(ModelFeature.Fill).And.Contains(ModelFeature.Script).And.Contains(ModelFeature.Dictionary).And.Contains(ModelFeature.Uses);
    });

    /// <summary>A moved table keeps its place when the diagram is opened again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PlacesAreRemembered() => Interface.RunAsync(static async view =>
    {
        var pane = await DiagramProbe.OpenSampleAsync(view);
        var box = DiagramProbe.Find(pane.Canvas, Orders);
        var title = pane.Canvas.ToView(box.RowBounds(DiagramBox.TitleRow).Center);
        DiagramProbe.Drag(pane.Canvas, title, title + Movement);
        var moved = box.Position;
        await Assert.That(await view.Shell.Pages.CloseAsync(view.Shell.Pages.Current!)).IsTrue();
        pane = await DiagramProbe.OpenAsync(view);
        await Assert.That(DiagramProbe.Find(pane.Canvas, Orders).Position).IsEqualTo(moved);
        pane.Arrange();
        await Interface.UntilAsync(() => DiagramProbe.Find(pane.Canvas, Orders).Position != moved);
    });

    /// <summary>After the user moved one table, other tables keep their places while tables are hidden, added or shortened, and none covers another.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ArrangementByHandStays() => Interface.RunAsync(static async view =>
    {
        var pane = await DiagramProbe.OpenSampleAsync(view);
        var canvas = pane.Canvas;
        canvas.Select(DiagramProbe.Find(canvas, Orders));
        Interface.Press(view, PhysicalKey.ArrowRight, RawInputModifiers.Shift);
        var places = DiagramProbe.Places(canvas);
        var stores = DiagramProbe.Find(canvas, Stores).Table;
        pane.Hide(DiagramProbe.Find(canvas, Stores).Model.Item);
        await Interface.UntilAsync(() => canvas.Scene?.Boxes.Count == SampleTables - 1);
        foreach (var (title, place) in DiagramProbe.Places(canvas))
        {
            await Assert.That(place).IsEqualTo(places[title]).Because(title);
        }

        // A table without a remembered place must not cover the others.
        var scene = DiagramScene.Create(pane.Graph!, [.. pane.Graph!.Choose(int.MaxValue)], false, canvas.Fonts, OnePlace(canvas, stores), CancellationToken.None);
        canvas.Show(scene, true);
        await Assert.That(DiagramProbe.Overlaps(canvas)).IsFalse();
        pane.Add([stores], stores);
        await Interface.UntilAsync(() => canvas.Selected?.Title is Stores);
        await Assert.That(DiagramProbe.Places(canvas)).IsEquivalentTo(places);
    });

    /// <summary>The selected table and those that are related to it stand out.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SelectionHighlightsNeighbors() => Interface.RunAsync(static async view =>
    {
        var pane = await DiagramProbe.OpenSampleAsync(view);
        var canvas = pane.Canvas;
        canvas.SetZoom(1);
        canvas.Reveal(DiagramProbe.Find(canvas, Customers));
        var plain = DiagramProbe.Outline(canvas, Customers);
        canvas.Select(DiagramProbe.Find(canvas, Customers));
        var selected = DiagramProbe.Outline(canvas, Customers);
        await Assert.That(selected).IsNotEqualTo(plain);
        canvas.Select(DiagramProbe.Find(canvas, Orders));
        await Assert.That(DiagramProbe.Outline(canvas, Customers)).IsEqualTo(selected);
        canvas.Select(DiagramProbe.Find(canvas, "products"));
        await Assert.That(DiagramProbe.Outline(canvas, Customers)).IsEqualTo(plain);
    });

    /// <summary>Enter goes through all results of a search, also through tables that the diagram adds for it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SearchContinuesAfterHiddenTables() => Interface.RunAsync(static async view =>
    {
        var pane = await DiagramProbe.OpenSampleAsync(view);
        var canvas = pane.Canvas;
        foreach (var name in (string[])[Customers, Stores])
        {
            var count = canvas.Scene!.Boxes.Count;
            pane.Hide(DiagramProbe.Find(canvas, name).Model.Item);
            await Interface.UntilAsync(() => canvas.Scene?.Boxes.Count == count - 1);
        }

        Interface.Press(view, PhysicalKey.F, RawInputModifiers.Control);
        Interface.Type(view, "s");
        var visited = new HashSet<string>(StringComparer.Ordinal);
        for (var step = 0; step < SampleTables; step++)
        {
            var before = canvas.Selected?.Title;
            Interface.Press(view, PhysicalKey.Enter);
            await Interface.UntilAsync(() => canvas.Selected is { } box && box.Title != before);
            _ = visited.Add(canvas.Selected!.Title);
        }

        await Assert.That(visited.Count).IsEqualTo(SampleTables);
    });

    /// <summary>The menu of the selected table opens with the keyboard, no matter which of its keys is released first.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task KeysOpenTheMenu() => Interface.RunAsync(static async view =>
    {
        var pane = await DiagramProbe.OpenSampleAsync(view);
        var requests = 0;
        pane.Canvas.Menu = (_, _) =>
        {
            requests++;
            return [];
        };
        var window = TopLevel.GetTopLevel(view)!;
        window.KeyPressQwerty(PhysicalKey.F10, RawInputModifiers.Shift);
        window.KeyReleaseQwerty(PhysicalKey.F10, RawInputModifiers.None);
        await Assert.That(requests).IsEqualTo(1);
        window.KeyPressQwerty(PhysicalKey.F10, RawInputModifiers.None);
        window.KeyReleaseQwerty(PhysicalKey.F10, RawInputModifiers.None);
        await Assert.That(requests).IsEqualTo(1);
    });

    /// <summary>The diagram fits into windows of every size, and its bars stay usable.</summary>
    /// <param name="width">Window width.</param>
    /// <param name="height">Window height.</param>
    /// <param name="theme">Color theme.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(640, 420, "Light")]
    [Arguments(1024, 700, "Dark")]
    [Arguments(1280, 860, "Light")]
    [Arguments(1920, 1080, "Dark")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DiagramFits(int width, int height, string theme) => Interface.RunAsync(
        settings => settings with { Theme = Enum.Parse<ThemeChoice>(theme) },
        async (_, view) =>
        {
            Interface.Resize(view, width, height);
            var pane = await DiagramProbe.OpenSampleAsync(view);
            await Assert.That(string.Join('\n', LayoutCheck.Problems(pane))).IsEmpty();
            await Assert.That(DiagramProbe.IsComplete(pane.Canvas)).IsTrue();
            var choosing = pane.ChooseAsync();
            await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
            await Assert.That(string.Join('\n', LayoutCheck.Problems(Interface.Find<DialogLayer>(view)))).IsEmpty();
            Interface.Type(view, Stores);
            Interface.Press(view, PhysicalKey.ArrowDown);
            Interface.Press(view, PhysicalKey.Space);
            Interface.Click(Interface.Find<DialogLayer>(view), "Show");
            await choosing;
            await Interface.UntilAsync(() => pane.Canvas.Scene?.Boxes.Count == SampleTables - 1);
        });

    /// <summary>The images contain every table, and the pixels of a large diagram stay within limits.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ImagesAreComplete() => Interface.RunAsync(static async view =>
    {
        var pane = await DiagramProbe.OpenSampleAsync(view);
        var canvas = pane.Canvas;
        using var folder = new TemporaryDirectory();
        await DiagramExport.SaveSvgAsync(pane, folder.File("tables.svg"));
        await DiagramExport.SavePngAsync(pane, folder.File("tables.png"));
        await Assert.That(view.Shell.Work.Latest.Value.IsError).IsFalse().Because(view.Shell.Work.Latest.Value.Text);
        var svg = await File.ReadAllTextAsync(folder.File("tables.svg"));
        var document = XDocument.Parse(svg);
        await Assert.That(document.Root!.Name.LocalName).IsEqualTo("svg");
        foreach (var box in canvas.Scene!.Boxes)
        {
            await Assert.That(svg).Contains($">{box.Title}<");
        }

        using var image = DiagramExport.Render(canvas, out var scale);
        await Assert.That(scale).IsGreaterThan(1);
        using var saved = new Avalonia.Media.Imaging.Bitmap(folder.File("tables.png"));
        await Assert.That(saved.PixelSize).IsEqualTo(image.PixelSize);
        await Assert.That(image.PixelSize.Width).IsGreaterThan((int)canvas.Scene.Bounds.Width);
    });

    /// <summary>A diagram of a thousand tables starts with the most related ones, and stays fluid when it shows all.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [NotInParallel]
    public async Task ThousandTablesStayFluid()
    {
        var script = new StringBuilder();
        for (var index = 0; index < ManyTables; index++)
        {
            var reference = index < SampleTables ? string.Empty : $", parent_id INTEGER REFERENCES t{index % SampleTables}(id), other_id INTEGER REFERENCES t{index / SampleTables}(id)";
            _ = script.Append("CREATE TABLE t").Append(index).Append(" (id INTEGER PRIMARY KEY, name VARCHAR, created TIMESTAMP, amount DECIMAL(10,2)").Append(reference).AppendLine(");");
        }

        await ModelSources.ShowAsync(ModelSources.Native, script.ToString(), async (view, _) =>
        {
            var started = Stopwatch.GetTimestamp();
            var pane = await DiagramProbe.OpenAsync(view);
            var first = Stopwatch.GetElapsedTime(started);
            await Assert.That(pane.Canvas.Scene!.Boxes.Count).IsEqualTo(DiagramPane.FirstTables);
            await Assert.That(string.Join('\n', LayoutCheck.Problems(pane))).IsEmpty();
            started = Stopwatch.GetTimestamp();
            Interface.Click(pane, "Show all 1,000");
            await Interface.UntilAsync(() => pane.Canvas.Scene?.Boxes.Count == ManyTables);
            await Assert.That(DiagramProbe.IsComplete(pane.Canvas)).IsTrue();
            var all = Stopwatch.GetElapsedTime(started);
            var times = new List<TimeSpan>(Frames);
            pane.FocusCanvas();
            for (var frame = 0; frame < Frames; frame++)
            {
                started = Stopwatch.GetTimestamp();
                Interface.Press(view, PhysicalKey.ArrowRight, RawInputModifiers.Control);
                GridWindow.Draw();
                times.Add(Stopwatch.GetElapsedTime(started));
            }

            times.Sort();
            await TestContext.Current!.OutputWriter.WriteLineAsync(
                $"60 tables: {first.TotalMilliseconds:F0} ms, 1,000: {all.TotalMilliseconds:F0} ms, frame {times[MiddleFrame].TotalMilliseconds:F1} ms, slowest {times[^1].TotalMilliseconds:F1} ms");
            await Assert.That(times[MiddleFrame]).IsLessThan(FrameLimit);
        });
    }

    /// <summary>Places one table onto the automatic place of another one.</summary>
    /// <param name="canvas">Diagram without the other table.</param>
    /// <param name="other">Other table.</param>
    /// <returns>The place by position in the graph.</returns>
    private static Dictionary<int, Point> OnePlace(DiagramCanvas canvas, int other)
    {
        var graph = canvas.Scene!.Graph;
        var automatic = DiagramScene.Create(graph, [.. graph.Choose(int.MaxValue)], false, canvas.Fonts, new Dictionary<int, Point>(), CancellationToken.None);
        return new() { [DiagramProbe.Find(canvas, Orders).Table] = automatic.Find(other)!.Position };
    }
}
