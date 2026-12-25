// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Data.Results;
using ReactiveDB.UI.Tests.Data.Editing;

namespace ReactiveDB.UI.Tests.Data.Guides;

/// <summary>Reads the shapes of results and moves the view.</summary>
public sealed class MapLayerTests
{
    /// <summary>Accepted error of a calculation.</summary>
    private const double Tolerance = 0.000001;

    /// <summary>Width and height of a view.</summary>
    private const double Size = 500;

    /// <summary>Position within a view.</summary>
    private const double Place = 100;

    /// <summary>Type of shapes.</summary>
    private const string Shape = "GEOMETRY";

    /// <summary>Column names with a position.</summary>
    private static readonly string[] Names = ["name", "latitude", "longitude"];

    /// <summary>Large results are represented by rows from every part, also when the rows arrive in pages.</summary>
    /// <param name="isLocal">Whether the rows are in memory.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task SamplesLargeResults(bool isLocal)
    {
        const int count = 200_000;
        const double degrees = 80;
        const int digits = 2;
        var rows = new object?[count][];
        for (var index = 0; index < count; index++)
        {
            rows[index] = [index, degrees * index / count, 0];
        }

        using var local = new RowList(Names);
        local.Replace(rows);
        using var paged = new MemoryRows(Names, rows);
        IRowSource source = isLocal ? local : paged;
        var columns = MapColumns.Find(Names, source.Count, source.Row);
        await Assert.That(columns).HasSingleItem();
        var layer = await MapLayer.ReadAsync(source, columns[0], CancellationToken.None);
        await Assert.That(layer.Shapes.Count).IsEqualTo(MapLayer.MaximumShapes);
        await Assert.That(layer.Bounds.Bottom).IsEqualTo(0);
        await Assert.That(layer.Bounds.Top).IsGreaterThan(degrees - 1);
        await Assert.That(rows[layer.Shapes[^1].Row][1]).IsEqualTo(layer.Shapes[^1].Points[0].Y);
        var top = MapText.Vertical(Math.Round(layer.Bounds.Top, digits), true);
        await Assert.That(MapText.Summary(layer)).IsEqualTo($"50,000 points between 0°, 0° and {top}, 0°. The map shows 50,000 of 200,000 rows.");
    }

    /// <summary>A sample of a stored result decodes few pages, and not one for each row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsFewPagesOfLargeResults()
    {
        const int most = 1_000;
        const int count = 200_000;
        var rows = new CountedRows(Names, count);
        var layer = await MapLayer.ReadAsync(rows, MapColumns.Find(Names, rows.Count, rows.Row)[0], CancellationToken.None);
        await Assert.That(layer.Shapes.Count).IsEqualTo(MapLayer.MaximumShapes);
        await Assert.That(rows.Reads).IsLessThanOrEqualTo(most);
    }

    /// <summary>The numbers at the edges of the map end at the poles and the date line, because other degrees do not exist.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EndsAtTheEdgesOfTheEarth()
    {
        const double far = 205;
        const double east = 180;
        const double north = 90;
        await Assert.That(new MapBounds(-far, -far, far, far).OnEarth()).IsEqualTo(new(-east, -north, east, north));
        await Assert.That(new MapBounds(-1, -1, 1, 1).OnEarth()).IsEqualTo(new(-1, -1, 1, 1));
    }

    /// <summary>Columns are recognized by their values or names, and rows without a position are counted.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FindsColumns()
    {
        string[] names = ["name", "from_lat", "from_lng", "route", "to_lat", "latitude"];
        using var rows = new RowList(names);
        rows.Replace([["a", 1M, 1, null, 1, "x"], ["b", null, 1, "LINESTRING (0 0, 3 4)", 1, "y"]]);
        var columns = MapColumns.Find(names, rows.Count, rows.Row);
        await Assert.That(string.Join('|', columns)).IsEqualTo("route|from_lat, from_lng");
        var layer = await MapLayer.ReadAsync(rows, columns[1], CancellationToken.None);
        await Assert.That(MapText.Summary(layer)).IsEqualTo("1 point at 1° N, 1° E. 1 without a position.");
    }

    /// <summary>The shapes of every source are read in the form in which its driver returns them.</summary>
    /// <param name="adapter">Source.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(GuideSources), nameof(GuideSources.All))]
    public async Task ReadsShapesOfSources(string adapter)
    {
        const string point = "0101000000000000000000F03F0000000000000040";
        var (type, value) = adapter switch
        {
            GuideSources.Native => (Shape, "'POINT (1 2)'"),
            Servers.MySql => (Shape, "ST_GeomFromText('POINT (1 2)', 4326)"),
            Servers.PostgreSql => ("BYTEA", $"decode('{point}', 'hex')"),
            Servers.SqlServer => (Shape, "geometry::Point(1, 2, 0)"),
            _ => ("BLOB", $"x'{point}'"),
        };
        await using var shop = await GuideShop.OpenAsync(adapter, $"CREATE TABLE spots (id INTEGER PRIMARY KEY, place {type}); INSERT INTO spots VALUES (1, {value})");
        var values = await SessionReader.FirstAsync(shop.Session, "SELECT id, place FROM spots");
        using var rows = new RowList("id", "place");
        rows.Replace(values);
        var columns = MapColumns.Find(rows.Columns.Current, rows.Count, rows.Row);
        await Assert.That(columns).HasSingleItem();
        var layer = await MapLayer.ReadAsync(rows, columns[0], CancellationToken.None);
        await Assert.That(layer.Shapes[0].Points[0]).IsEqualTo(new(1, 1 + 1));
        await Assert.That(layer.Shapes[0].Kind).IsEqualTo(ShapeKind.Point);
    }

    /// <summary>The distance to a shape is zero within an area, but not in its holes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MeasuresDistances()
    {
        var builder = new ShapeBuilder();
        await Assert.That(WktReader.TryRead("POLYGON ((0 0, 10 0, 10 10, 0 10, 0 0), (4 4, 6 4, 6 6, 4 6, 4 4))", builder)).IsTrue();
        var shape = builder.Build(0)!;
        const double middle = 5;
        await Assert.That(shape.Distance(1, 1, 1)).IsEqualTo(0);
        await Assert.That(shape.Distance(middle, middle, 1)).IsEqualTo(1);
        await Assert.That(shape.Distance(-1, middle, 1)).IsEqualTo(1);
    }

    /// <summary>The whole layer is visible at first, and the position below the pointer stays while the size changes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MovesTheView()
    {
        var builder = new ShapeBuilder();
        await Assert.That(WktReader.TryRead("LINESTRING (1000 1000, 3000 2000)", builder)).IsTrue();
        var shape = builder.Build(0)!;
        var layer = new MapLayer([shape], shape.Bounds, 1, 1);
        var whole = MapCamera.Fit(layer, Size, Size);
        await Assert.That(whole.Bounds.With(shape.Bounds)).IsEqualTo(whole.Bounds);
        var place = new MapPoint(Place, Place);
        var before = whole.ToMap(place);
        const double factor = 8;
        var near = whole.Zoom(factor, place, whole);
        var after = near.ToMap(place);
        await Assert.That(after.X).IsEqualTo(before.X).Within(Tolerance);
        await Assert.That(after.Y).IsEqualTo(before.Y).Within(Tolerance);
        await Assert.That(near.Scale).IsEqualTo(whole.Scale * factor).Within(Tolerance);
        var moved = near.Move(Place, -Place).ToScreen(before);
        await Assert.That(moved.X).IsEqualTo(Place + Place).Within(Tolerance);
        await Assert.That(moved.Y).IsEqualTo(0).Within(Tolerance);
    }
}
