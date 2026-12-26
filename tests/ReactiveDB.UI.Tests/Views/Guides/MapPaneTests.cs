// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Features.Queries;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Features.Guides;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Guides;

namespace ReactiveDB.UI.Tests.Views.Guides;

/// <summary>Uses the map of a result.</summary>
public sealed class MapPaneTests
{
    /// <summary>Query with shapes of every kind.</summary>
    private const string Shapes = """
        SELECT 'park' AS name, 'POLYGON ((0 0, 10 0, 10 10, 0 10, 0 0))' AS place UNION ALL SELECT 'path', 'LINESTRING (0 0, 20 20)' UNION ALL SELECT 'tree', 'POINT (5 5)'
        """;

    /// <summary>The shops of the sample appear on a map that is used with the keyboard and the mouse.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ShowsShops() => Interface.RunAsync(static async view =>
    {
        const int shops = 8;
        var pane = await OpenAsync(view, "SELECT * FROM stores ORDER BY id");
        var map = pane.Map;
        await Assert.That(map.Layer.Shapes.Count).IsEqualTo(shops);
        await Assert.That(GuidePages.Texts(pane)).Contains("8 points between 38.72° N, 9.14° W and 59.91° N, 16.37° E.");
        var peer = ControlAutomationPeer.CreatePeerForElement(map);
        await Assert.That(peer.GetName()).StartsWith("Map, 8 points");
        await Assert.That(FocusFinder.Focus(map)).IsTrue();
        Interface.Press(view, PhysicalKey.PageDown);
        await Assert.That(GuidePages.Texts(pane)).Contains("city: Lisbon");
        await Assert.That(((IValueProvider)peer).Value).Contains("city: Lisbon");
        Interface.Press(view, PhysicalKey.PageUp);
        await Assert.That(((IValueProvider)peer).Value).Contains("city: Oslo");

        var whole = map.Camera;
        Interface.Press(view, PhysicalKey.Equal);
        await Assert.That(map.Camera.Scale).IsGreaterThan(whole.Scale);
        Interface.Press(view, PhysicalKey.ArrowRight);
        await Assert.That(map.Camera.Middle.X).IsGreaterThan(whole.Middle.X);
        Interface.Press(view, PhysicalKey.Home);
        await Assert.That(map.Camera).IsEqualTo(whole);
        Interface.Press(view, PhysicalKey.Escape);
        await Assert.That(map.Selected).IsNull();

        Click(map, map.Layer.Shapes[1].Points[0]);
        await Assert.That(GuidePages.Texts(pane)).Contains("city: Prague");
        Interface.Click(view, "Zoom in (+ or mouse wheel)");
        await Assert.That(map.Camera.Scale).IsGreaterThan(whole.Scale);
        Interface.Click(view, "Show everything (Home)");
        await Assert.That(map.Camera).IsEqualTo(whole);
    });

    /// <summary>A click finds the smallest shape at a position, the wheel changes the size and dragging moves the map.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FindsShapes() => Interface.RunAsync(static async view =>
    {
        const double inside = 2;
        const double far = 9;
        const double outside = 16;
        const int drag = 40;
        var map = (await OpenAsync(view, Shapes)).Map;
        Click(map, new(far, inside));
        await Assert.That(map.Selected!.Kind).IsEqualTo(ShapeKind.Area);
        Click(map, new(inside, inside));
        await Assert.That(map.Selected!.Kind).IsEqualTo(ShapeKind.Line);
        Click(map, new(outside, inside));
        await Assert.That(map.Selected).IsNull();

        var window = TopLevel.GetTopLevel(map)!;
        var point = Position(map, new(inside, inside));
        window.MouseMove(point);
        await Assert.That(ToolTip.GetTip(map) as string).Contains("name: path");
        var whole = map.Camera;
        window.MouseWheel(point, new(0, 1));
        await Assert.That(map.Camera.Scale).IsGreaterThan(whole.Scale);
        var before = map.Camera.Middle;
        window.MouseDown(point, MouseButton.Left);
        window.MouseMove(point.WithX(point.X - drag));
        window.MouseUp(point.WithX(point.X - drag), MouseButton.Left);
        await Assert.That(map.Camera.Middle.X).IsGreaterThan(before.X);
        await Assert.That(map.Selected).IsNull();
    });

    /// <summary>The same map shows the rows of a repeated query, with the chosen column, the visible part and the selected shape.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RepeatedQueryKeepsTheView() => Interface.RunAsync(static async view =>
    {
        const string places = """
            CREATE TABLE places AS SELECT 'tree' AS name, 'POINT (1 1)' AS first, 'POINT (5 5)' AS second UNION ALL SELECT 'path', 'POINT (2 2)', 'LINESTRING (0 0, 20 20)'
            """;
        var session = await GuidePages.OpenSampleAsync(view);
        _ = await session.ExecuteAsync(places, CancellationToken.None);
        var pane = await OpenAsync(view, session, "SELECT * FROM places ORDER BY name DESC");
        var map = pane.Map;
        var columns = Interface.Find<ComboBox>(pane);
        columns.SelectedIndex = 1;
        await pane.Ready;
        await Assert.That(FocusFinder.Focus(map)).IsTrue();
        Interface.Press(view, PhysicalKey.PageDown);
        await Assert.That(GuidePages.Texts(pane)).Contains("name: tree");
        Interface.Press(view, PhysicalKey.Equal);
        Interface.Press(view, PhysicalKey.ArrowRight);
        var (count, camera) = (map.Layer.Shapes.Count, map.Camera);
        Interface.Find<ToggleSwitch>(view, static live => live.IsEffectivelyVisible).IsChecked = true;
        _ = await session.ExecuteAsync("INSERT INTO places VALUES ('wall', 'POINT (3 3)', 'POINT (7 7)')", CancellationToken.None);
        await Interface.UntilAsync(() => map.Layer.Shapes.Count > count);
        await Assert.That(Interface.Find<MapPane>(view)).IsSameReferenceAs(pane);
        await Assert.That(columns.SelectedIndex).IsEqualTo(1);
        await Assert.That(map.Camera).IsEqualTo(camera);
        await Assert.That(GuidePages.Texts(pane)).Contains("name: tree");
        await Assert.That(FocusFinder.IsWithin(map)).IsTrue();
    });

    /// <summary>A result without positions has no map, and a closed page releases its shapes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ReleasesShapes() => Interface.RunAsync(static async view =>
    {
        var pane = await OpenAsync(view, Shapes);
        await Assert.That(pane.Map.Layer.Shapes).IsNotEmpty();
        ((QueryPage)view.Shell.Pages.Current!).Query.Load("SELECT id, city FROM stores");
        Interface.Press(view, PhysicalKey.F5);
        await Interface.UntilAsync(() => GuidePages.Tab(view, MapPane.Title) is null);
        await Assert.That(pane.Map.Layer.Shapes).IsEmpty();
        await Assert.That(pane.Map.Selected).IsNull();
    });

    /// <summary>The map is drawn in small and large windows of both themes.</summary>
    /// <param name="width">Window width.</param>
    /// <param name="height">Window height.</param>
    /// <param name="theme">Theme.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(GuideWindows), nameof(GuideWindows.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FitsEveryWindow(int width, int height, string theme) => Interface.RunAsync(
        settings => settings with { Theme = Enum.Parse<ThemeChoice>(theme) },
        async (_, view) =>
        {
            const double smallest = 60;
            Interface.Resize(view, width, height);
            var pane = await OpenAsync(view, "SELECT s.*, 'POINT (1 2)' AS place FROM stores AS s");
            Interface.Press(view, PhysicalKey.PageDown);
            await Assert.That(pane.Map.Bounds.Height).IsGreaterThan(smallest);
            await GuidePages.CheckLayoutAsync(pane, "map");
        });

    /// <summary>Runs a query in an editor and shows its map.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="sql">Query.</param>
    /// <returns>The map with its shapes.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static async Task<MapPane> OpenAsync(MainView view, string sql) => await OpenAsync(view, await GuidePages.OpenSampleAsync(view), sql);

    /// <summary>Opens the map of a query.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="session">Source.</param>
    /// <param name="sql">Query.</param>
    /// <returns>The map with its shapes.</returns>
    private static async Task<MapPane> OpenAsync(MainView view, IDataSession session, string sql)
    {
        view.Shell.OpenEditor!(session, sql, "Places");
        Interface.Press(view, PhysicalKey.F5);
        TabStripItem? tab = null;
        await Interface.UntilAsync(() =>
        {
            tab = GuidePages.Tab(view, MapPane.Title);
            return tab is not null;
        });
        tab!.IsSelected = true;
        var pane = Interface.Find<MapPane>(view);
        await pane.Ready;
        pane.UpdateLayout();
        return pane;
    }

    /// <summary>Finds the pixels of a position.</summary>
    /// <param name="map">Map.</param>
    /// <param name="place">Position of the data.</param>
    /// <returns>Position in the window.</returns>
    private static Point Position(MapView map, in MapPoint place)
    {
        var (x, y) = map.Camera.ToScreen(place);
        return map.TranslatePoint(new(x, y), TopLevel.GetTopLevel(map)!)!.Value;
    }

    /// <summary>Clicks a position.</summary>
    /// <param name="map">Map.</param>
    /// <param name="place">Position of the data.</param>
    private static void Click(MapView map, in MapPoint place)
    {
        var (window, point) = (TopLevel.GetTopLevel(map)!, Position(map, place));
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
    }
}
