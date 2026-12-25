// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features.Guides.Tasks;

/// <summary>Tasks with positions on the earth, routes and similar rows.</summary>
internal static class PlaceTasks
{
    /// <summary>Loads the functions for shapes.</summary>
    private const string Spatial = "LOAD spatial";

    /// <summary>Value name of the column with the position.</summary>
    private const string Place = "place";

    /// <summary>Value name of the column with the degrees east.</summary>
    private const string East = "east";

    /// <summary>Value name of the kind of a center or an area.</summary>
    private const string Kind = "kind";

    /// <summary>Value name of a northern position.</summary>
    private const string NorthValue = "latitude";

    /// <summary>Value name of an eastern position.</summary>
    private const string EastValue = "longitude";

    /// <summary>Value name of the largest distance.</summary>
    private const string Radius = "radius";

    /// <summary>Value name of the table with areas.</summary>
    private const string Areas = "areas";

    /// <summary>Value name of the column with the areas.</summary>
    private const string Area = "area";

    /// <summary>Value name of the column with the names of areas.</summary>
    private const string AreaName = "areaName";

    /// <summary>Value name of a share of a route.</summary>
    private const string Share = "share";

    /// <summary>Value name of the end of a part of a route.</summary>
    private const string End = "end";

    /// <summary>Kind that uses coordinates.</summary>
    private const string PointKind = "point";

    /// <summary>Kind that counts rows.</summary>
    private const string Counted = "count";

    /// <summary>Kind that finds rows outside.</summary>
    private const string Outside = "outside";

    /// <summary>Kind that cuts a part out of a route.</summary>
    private const string PartKind = "part";

    /// <summary>Name of the column with the distance.</summary>
    private const string Distance = "Distance in km";

    /// <summary>Average radius of the earth in kilometers.</summary>
    private const string EarthRadius = "6371.0088";

    /// <summary>First distance in kilometers.</summary>
    private const int FirstRadius = 100;

    /// <summary>First share of a route in percent.</summary>
    private const int FirstShare = 50;

    /// <summary>A whole route in percent.</summary>
    private const int Whole = 100;

    /// <summary>First number of similar rows.</summary>
    private const int FirstRows = 10;

    /// <summary>Largest latitude.</summary>
    private const int MaximumLatitude = 90;

    /// <summary>Largest longitude.</summary>
    private const int MaximumLongitude = 180;

    /// <summary>Gets the tasks.</summary>
    internal static IReadOnlyList<GuideTask> All { get; } =
    [
        new("nearby-places", "Nearby places", "Finds the rows within some kilometers of a place, the nearest first.", GuideTopic.Places, NearbyFields, Nearby)
            { Words = "distance radius latitude longitude geometry spatial map" },
        new("points-in-area", "Points in areas", "Finds out in which area each point is, such as the district of a shop.", GuideTopic.Places, AreaFields, Contain)
            { Words = "contains polygon zone region spatial join geometry", Flavors = SqlFlavor.Native },
        new("along-route", "Positions along a route", "Finds the point at a share of a route, a part of it, or where a place lies on it.", GuideTopic.Places, RouteFields, Route)
            { Words = "linear referencing line interpolate locate substring geometry", Flavors = SqlFlavor.Native },
        new("similar-rows", "Similar rows", "Finds the rows whose vector is most similar to that of another row.", GuideTopic.Places, SimilarFields, Similar)
            { Words = "vector embedding nearest neighbor cosine similarity search", Flavors = SqlFlavor.Native },
    ];

    /// <summary>Describes the position of the rows.</summary>
    /// <param name="form">Form.</param>
    /// <returns>The fields.</returns>
    private static FormField[] PositionFields(GuideForm form) =>
    [
        form.TableField(ColumnUse.Position),
        form.ColumnField(Place, "Position or latitude", ColumnUse.Position),
        form.ColumnField(East, "Longitude", ColumnUse.Longitude) with { IsVisible = values => !IsShape(form, values) },
    ];

    /// <summary>Describes a position to enter.</summary>
    /// <param name="isVisible">Decides whether the fields are visible.</param>
    /// <returns>The fields.</returns>
    private static FormField[] PointFields(Func<FormValues, bool> isVisible) =>
    [
        FormField.Number(NorthValue, "Latitude (north)", 0) with { IsRequired = true, Minimum = -MaximumLatitude, Maximum = MaximumLatitude, IsVisible = isVisible },
        FormField.Number(EastValue, "Longitude (east)", 0) with { IsRequired = true, Minimum = -MaximumLongitude, Maximum = MaximumLongitude, IsVisible = isVisible },
    ];

    /// <summary>Reports whether the position is one column with a shape.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>Whether no longitude is needed.</returns>
    private static bool IsShape(GuideForm form, FormValues values) =>
        values.Choice<TableModel>(GuideForm.Table) is { } table && form.Find(values, Place) is { } column && ColumnFit.Score(form.Source, table, column, ColumnUse.Shape) != ColumnFit.None;

    /// <summary>Reads a degree or another number with limits.</summary>
    /// <param name="values">Values.</param>
    /// <param name="id">Value name.</param>
    /// <param name="minimum">Smallest value.</param>
    /// <param name="maximum">Largest value.</param>
    /// <returns>The SQL literal.</returns>
    /// <exception cref="ArgumentException">The number is missing or not within the limits.</exception>
    private static string Number(FormValues values, string id, decimal minimum, decimal maximum) => values.Number(id) is { } number && number >= minimum && number <= maximum
        ? SqlParts.Number(number)
        : throw new ArgumentException($"Enter a number from {minimum:0.##} to {maximum:0.##}.");

    /// <summary>Describes the choices of a search for nearby places.</summary>
    /// <param name="form">Form.</param>
    /// <returns>The fields.</returns>
    private static FormField[] NearbyFields(GuideForm form)
    {
        var row = new RowChoice(form).Fields("Row whose", ColumnUse.Group);
        for (var index = 0; index < row.Length; index++)
        {
            row[index] = row[index] with { IsVisible = static values => values.Text(Kind).Length == 0 };
        }

        return
        [
            .. PositionFields(form),
            FormField.Choice(Kind, "Near", new("a row of the table", string.Empty), new("coordinates", PointKind)),
            .. row,
            .. PointFields(static values => values.Text(Kind) == PointKind),
            FormField.Number(Radius, "Within kilometers", FirstRadius) with { IsRequired = true, Minimum = 0 },
        ];
    }

    /// <summary>Writes a search for nearby places.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>The query.</returns>
    private static GuideScript Nearby(GuideForm form, FormValues values)
    {
        const string latitude = "center_latitude";
        const string longitude = "center_longitude";
        const string shape = "center_place";
        var table = form.Model(values);
        var isShape = IsShape(form, values);
        var isPoint = values.Text(Kind) == PointKind;
        var place = form.Value(values, Place);
        var row = new RowChoice(form);
        var east = isShape ? string.Empty : form.Value(values, East);
        string center;
        if (isPoint)
        {
            var (north, west) = (Number(values, NorthValue, -MaximumLatitude, MaximumLatitude), Number(values, EastValue, -MaximumLongitude, MaximumLongitude));
            center = isShape ? $"SELECT ST_Point({west}, {north}) AS {shape}" : $"SELECT {north} AS {latitude}, {west} AS {longitude}";
        }
        else
        {
            var columns = isShape ? $"{place} AS {shape}" : $"{place} AS {latitude}, {east} AS {longitude}";
            center = $"SELECT {form.Parts.Top(1)}{columns} FROM {form.From(values)} WHERE {row.Condition(values)}{form.Parts.Limit(1).Replace('\n', ' ')}";
        }

        var distance = isShape
            ? $"ST_Distance_Spheroid(ST_Centroid({place}), ST_Centroid({shape})) / 1000"
            : Sphere(form, place, east, latitude, longitude);
        var name = form.Read(GuideForm.Free(table, Distance));
        var near = Number(values, Radius, 0, decimal.MaxValue);
        var sql = $"""
            SELECT *
            FROM (
                SELECT t.*, {distance} AS {name}
                FROM {form.From(values)} AS t CROSS JOIN ({center}) AS c) AS q
            WHERE {name} <= {near}
            """;
        var where = isPoint ? "the coordinates" : row.Describe(values);
        var meaning = $"Rows of {table.Item.Name} within {near} km of {where}, the nearest first.";
        return new(meaning, sql) { Order = $"ORDER BY {name}", Setup = isShape ? Spatial : string.Empty, Reads = [table] };
    }

    /// <summary>Writes the distance on a sphere in kilometers, which works on every source.</summary>
    /// <param name="form">Form.</param>
    /// <param name="north">Latitude of a row.</param>
    /// <param name="east">Longitude of a row.</param>
    /// <param name="centerNorth">Latitude of the center.</param>
    /// <param name="centerEast">Longitude of the center.</param>
    /// <returns>The SQL expression.</returns>
    private static string Sphere(GuideForm form, string north, string east, string centerNorth, string centerEast)
    {
        // The angle of a whole number is a whole number in SQL Server.
        Func<string, string> angle = form.Source.Flavor is SqlFlavor.SqlServer ? static degrees => $"radians(CAST({degrees} AS float))" : static degrees => $"radians({degrees})";
        var chord = $"power(sin({angle($"{north} - {centerNorth}")} / 2), 2) + cos({angle(north)}) * cos({angle(centerNorth)}) * power(sin({angle($"{east} - {centerEast}")} / 2), 2)";

        // Rounding can make the value of opposite places larger than one, which has no arc sine.
        var smaller = form.Source.Flavor switch
        {
            SqlFlavor.Sqlite => $"min(1, {chord})",
            SqlFlavor.SqlServer => $"(SELECT min(v) FROM (VALUES (1), ({chord})) AS s(v))",
            _ => $"least(1, {chord})",
        };
        return $"2 * {EarthRadius} * asin(sqrt({smaller}))";
    }

    /// <summary>Describes the choices of a search for points in areas.</summary>
    /// <param name="form">Form.</param>
    /// <returns>The fields.</returns>
    private static FormField[] AreaFields(GuideForm form) =>
    [
        .. PositionFields(form),
        form.TableField(Areas, "Table with the areas", false, null, [ColumnUse.Area]),
        form.ColumnField(Area, "Areas in", ColumnUse.Area, false, Areas),
        form.ColumnField(AreaName, "Name of an area", ColumnUse.Group, false, Areas),
        FormField.Choice(Kind, "Show", new("each point with its area", string.Empty), new("number of points in each area", Counted), new("points outside every area", Outside)),
    ];

    /// <summary>Writes a search for points in areas.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>The query.</returns>
    private static GuideScript Contain(GuideForm form, FormValues values)
    {
        var (table, areas) = (form.Model(values), form.Model(values, Areas));
        var rows = new PlainRows(form, table);
        var point = $"t.{rows.Bare(form.Name(values, Place))}";
        var place = IsShape(form, values) ? $"ST_Centroid({point})" : $"ST_Point(t.{rows.Bare(form.Name(values, East))}, {point})";
        var condition = $"ST_Contains(a.shape, {place})";

        // Points and lines contain nothing and are refused by the function.
        var area = form.Value(values, Area, Areas);
        var surface = $"CASE WHEN ST_GeometryType({area}) IN ('POLYGON', 'MULTIPOLYGON') THEN {area} END";
        var names = $"(SELECT {surface} AS shape, {form.Value(values, AreaName, Areas)} AS label FROM {form.From(values, Areas)}) AS a";
        var label = form.As(form.Name(values, AreaName, Areas));
        var (sql, order, meaning) = values.Text(Kind) switch
        {
            Counted => (
                $"SELECT a.label{label}, count(t.found){form.As("Number of rows")}\nFROM {names}\nLEFT JOIN (SELECT *, 1 AS found FROM {rows.From} AS r) AS t ON {condition}\nGROUP BY a.label",
                "ORDER BY 2 DESC, 1",
                $"Number of rows of {table.Item.Name} in each area of {areas.Item.Name}."),
            Outside => (
                $"SELECT {rows.All("t")}\nFROM {rows.From} AS t\nWHERE NOT EXISTS (SELECT 1 FROM {names} WHERE {condition})",
                string.Empty,
                $"Rows of {table.Item.Name} that are outside every area of {areas.Item.Name}."),
            _ => (
                $"SELECT {rows.All("t")}, a.label{form.As(GuideForm.Free(table, "Area"))}\nFROM {rows.From} AS t\nJOIN {names} ON {condition}",
                string.Empty,
                $"Rows of {table.Item.Name} with the area of {areas.Item.Name} that contains them."),
        };
        return new(meaning, sql) { Order = order, Setup = Spatial, Reads = [table, areas] };
    }

    /// <summary>Describes the choices of a position on a route.</summary>
    /// <param name="form">Form.</param>
    /// <returns>The fields.</returns>
    private static FormField[] RouteFields(GuideForm form) =>
    [
        form.TableField(ColumnUse.Route),
        form.ColumnField(Place, "Routes in", ColumnUse.Route),
        FormField.Choice(Kind, "Find", new("the point at a share of the route", string.Empty), new("a part of the route", PartKind), new("where a place lies on the route", PointKind)),
        FormField.Number(Share, "From percent", FirstShare) with { IsRequired = true, Minimum = 0, Maximum = Whole, IsVisible = static values => values.Text(Kind) != PointKind },
        FormField.Number(End, "To percent", Whole) with { IsRequired = true, Minimum = 0, Maximum = Whole, IsVisible = static values => values.Text(Kind) == PartKind },
        .. PointFields(static values => values.Text(Kind) == PointKind),
    ];

    /// <summary>Writes a position on a route.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>The query.</returns>
    /// <exception cref="ArgumentException">The part ends before it starts.</exception>
    private static GuideScript Route(GuideForm form, FormValues values)
    {
        var table = form.Model(values);
        var line = form.Value(values, Place);
        string columns;
        string meaning;
        if (values.Text(Kind) == PointKind)
        {
            var place = $"ST_Point({Number(values, EastValue, -MaximumLongitude, MaximumLongitude)}, {Number(values, NorthValue, -MaximumLatitude, MaximumLatitude)})";
            var located = $"ST_LineLocatePoint({line}, {place})";
            var nearest = $"ST_LineInterpolatePoint({line}, {located})";
            columns = $"{located} * 100{form.As("Percent of the route")}, {nearest}{form.As("Nearest point")}, ST_Distance_Spheroid({nearest}, {place}) / 1000{form.As(Distance)}";
            meaning = $"Where the place lies on each route of {table.Item.Name}.";
        }
        else if (values.Text(Kind) == PartKind)
        {
            var (from, to) = (Number(values, Share, 0, Whole), Number(values, End, 0, Whole));
            if (values.Number(Share) > values.Number(End))
            {
                throw new ArgumentException("The part must end after it starts.");
            }

            var cut = $"ST_LineSubstring({line}, {from} / 100.0, {to} / 100.0)";
            columns = $"{cut}{form.As("Part")}, ST_Length({cut}){form.As("Length of the part")}";
            meaning = $"The part from {from} to {to} percent of each route of {table.Item.Name}.";
        }
        else
        {
            var share = Number(values, Share, 0, Whole);
            var point = $"ST_LineInterpolatePoint({line}, {share} / 100.0)";
            columns = $"{point}{form.As("Point")}, ST_Y({point}){form.As("Latitude")}, ST_X({point}){form.As("Longitude")}";
            meaning = $"The point at {share} percent of each route of {table.Item.Name}.";
        }

        var others = new List<string>();
        foreach (var column in table.Columns)
        {
            if (column.Name != form.Name(values, Place))
            {
                others.Add($"{form.Read(column.Name)}, ");
            }
        }

        var sql = $"SELECT {string.Concat(others)}{columns}\nFROM {form.From(values)}\nWHERE {line} IS NOT NULL AND ST_GeometryType({line}) = 'LINESTRING'";
        return new(meaning, sql) { Setup = Spatial, Reads = [table] };
    }

    /// <summary>Describes the choices of a search for similar rows.</summary>
    /// <param name="form">Form.</param>
    /// <returns>The fields.</returns>
    private static FormField[] SimilarFields(GuideForm form) =>
    [
        form.TableField(ColumnUse.Vector, ColumnUse.Key),
        form.ColumnField(Place, "Vectors in", ColumnUse.Vector),
        .. new RowChoice(form).Fields("Similar to the row whose", ColumnUse.Key),
        FormField.Choice(Kind, "Compare by", new("direction (cosine)", "<=>"), new("distance", "<->")),
        TaskFields.WholeField(TaskFields.Count, "Number of rows", FirstRows),
    ];

    /// <summary>Writes a search for similar rows.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>The query.</returns>
    private static GuideScript Similar(GuideForm form, FormValues values)
    {
        var table = form.Model(values);
        var row = new RowChoice(form);
        var condition = row.Condition(values);
        var name = form.Read(GuideForm.Free(table, "Distance"));
        var vector = form.Value(values, Place);
        var count = TaskFields.Whole(values, TaskFields.Count);
        var sql = $"""
            SELECT t.*, {vector} {values.Text(Kind)} (SELECT {vector} FROM {form.From(values)} WHERE {condition} LIMIT 1) AS {name}
            FROM {form.From(values)} AS t
            WHERE NOT ({condition}) AND {vector} IS NOT NULL
            """;
        return new($"The {count:N0} rows of {table.Item.Name} that are most similar to {row.Describe(values)}.", sql) { Order = $"ORDER BY {name}{form.Parts.Limit(count)}", Reads = [table] };
    }
}
