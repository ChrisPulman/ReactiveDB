// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data;

/// <summary>Reads the shapes that SQL Server stores as geography and geometry. The library of Microsoft that does it needs Windows.</summary>
internal sealed class SqlServerShape
{
    /// <summary>Word before the number of a reference system.</summary>
    private const string SystemWord = "SRID=";

    /// <summary>Text of a shape without points.</summary>
    private const string Empty = "EMPTY";

    /// <summary>Stored bytes of a coordinate.</summary>
    private const int NumberBytes = sizeof(double);

    /// <summary>Stored bytes of the reference system and the version, after which the properties follow.</summary>
    private const int HeaderBytes = sizeof(int) + 1;

    /// <summary>Property of shapes with heights.</summary>
    private const int HasHeights = 1;

    /// <summary>Property of shapes with measures.</summary>
    private const int HasMeasures = 2;

    /// <summary>Property of a single point.</summary>
    private const int IsPoint = 8;

    /// <summary>Property of a line with two points.</summary>
    private const int IsLine = 16;

    /// <summary>Reference system of coordinates on the earth that text has when it names none.</summary>
    private const int DefaultEarth = 4326;

    /// <summary>Kind of a figure made of lines and arcs.</summary>
    private const int Composite = 3;

    /// <summary>Kind of a figure made of arcs in version 2.</summary>
    private const int Arc = 2;

    /// <summary>First version whose figures can have arcs.</summary>
    private const int CurveVersion = 2;

    /// <summary>Kind of a point.</summary>
    private const int Point = 1;

    /// <summary>Kind of a line.</summary>
    private const int Line = 2;

    /// <summary>Kind of a polygon.</summary>
    private const int Polygon = 3;

    /// <summary>Kind of a collection of points, the first kind that contains other shapes.</summary>
    private const int FirstCollection = 4;

    /// <summary>Kind of a collection of any shapes, the last kind that contains other shapes.</summary>
    private const int LastCollection = 7;

    /// <summary>Kind of a curve of lines and arcs.</summary>
    private const int CompoundCurve = 9;

    /// <summary>Kind of a polygon with arcs.</summary>
    private const int CurvePolygon = 10;

    /// <summary>Kind of the whole earth.</summary>
    private const int FullGlobe = 11;

    /// <summary>Names by kind.</summary>
    private static readonly string[] Names =
    [
        string.Empty, "POINT", "LINESTRING", "POLYGON", "MULTIPOINT", "MULTILINESTRING", "MULTIPOLYGON", "GEOMETRYCOLLECTION", "CIRCULARSTRING", "COMPOUNDCURVE", "CURVEPOLYGON", "FULLGLOBE",
    ];

    /// <summary>Coordinates of each point: east, north, height and measure.</summary>
    private readonly double[][] _points;

    /// <summary>Kind and first point of each figure.</summary>
    private readonly (int Kind, int Start)[] _figures;

    /// <summary>Containing shape, first figure and kind of each shape.</summary>
    private readonly (int Parent, int Figure, int Kind)[] _shapes;

    /// <summary>Whether figures can have arcs.</summary>
    private readonly bool _hasCurves;

    /// <summary>Initializes a new instance of the <see cref="SqlServerShape"/> class.</summary>
    /// <param name="data">Stored bytes.</param>
    /// <param name="isEarth">Whether the first number of a point is its degrees north.</param>
    private SqlServerShape(ReadOnlySpan<byte> data, bool isEarth)
    {
        var properties = data[HeaderBytes];
        _hasCurves = data[HeaderBytes - 1] >= CurveVersion;
        var rest = data[(HeaderBytes + 1)..];
        var isSimple = (properties & (IsPoint | IsLine)) != 0;
        var count = isSimple ? 1 + ((properties & IsLine) / IsLine) : Count(ref rest);
        _points = Points(ref rest, count, isEarth, properties);
        if (isSimple)
        {
            _figures = [(1, 0)];
            _shapes = [(-1, 0, count == 1 ? Point : Line)];
            return;
        }

        _figures = new (int, int)[Count(ref rest)];
        for (var index = 0; index < _figures.Length; index++)
        {
            _figures[index] = (Kind(ref rest), Next(ref rest));
        }

        _shapes = new (int, int, int)[Count(ref rest)];
        for (var index = 0; index < _shapes.Length; index++)
        {
            var (parent, figure) = (Next(ref rest), Next(ref rest));
            _shapes[index] = (parent, figure, Kind(ref rest));
        }
    }

    /// <summary>Writes a shape as well-known text, with its reference system before it when that is an unusual one.</summary>
    /// <param name="data">Stored bytes.</param>
    /// <param name="isEarth">Whether the column holds places on the earth instead of a plane.</param>
    /// <returns>The text, or null when the bytes hold curves of lines and arcs or no shape.</returns>
    internal static string? Format(ReadOnlySpan<byte> data, bool isEarth)
    {
        try
        {
            var shape = new SqlServerShape(data, isEarth);
            var system = BinaryPrimitives.ReadInt32LittleEndian(data);
            var text = new StringBuilder(system == (isEarth ? DefaultEarth : 0) ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"{SystemWord}{system};"));
            return shape.HasUnknownCurve() ? null : shape.Write(text, 0, true).ToString();
        }
        catch (Exception error) when (error is ArgumentException or IndexOutOfRangeException or OverflowException)
        {
            return null;
        }
    }

    /// <summary>
    /// Writes the value of a column. The server does not read the reference system that <see cref="Format"/> puts before a shape, and it needs the same type in all
    /// rows of a statement, although every value of a column for any type has its own.
    /// </summary>
    /// <param name="type">Declared type of the column, or null.</param>
    /// <param name="value">Value.</param>
    /// <param name="sql">Literal or marker of the value.</param>
    /// <returns>The same SQL, or an expression that creates the value.</returns>
    internal static string Value(string? type, object? value, string sql)
    {
        if (value is not null && SqlServerTypes.Any.Equals(type, StringComparison.OrdinalIgnoreCase))
        {
            return Cast(sql, SqlServerTypes.Any);
        }

        if (type is null || value is not string text || !text.StartsWith(SystemWord, StringComparison.Ordinal))
        {
            return sql;
        }

        var name = SqlServerTypes.Standard(type).Name;
        return name is "geography" or "geometry"
            ? $"{name}::STGeomFromText(STUFF({sql}, 1, CHARINDEX(N';', {sql}), N''), SUBSTRING({sql}, {SystemWord.Length + 1}, CHARINDEX(N';', {sql}) - {SystemWord.Length + 1}))"
            : sql;
    }

    /// <summary>
    /// Selects how the parameters of a column are written in a statement with several rows. The server would give all of them the type of one, which can round or refuse the others.
    /// </summary>
    /// <param name="type">Declared type of the column.</param>
    /// <returns>A function of a value and its marker.</returns>
    internal static Func<object, string, string> Writer(string type) => SqlServerTypes.Standard(type).Name switch
    {
        "decimal" or "numeric" or "money" or "smallmoney" => (_, marker) => Cast(marker, type),
        SqlServerTypes.Any or "geography" or "geometry" => (value, marker) => Value(type, value, marker),
        _ => static (_, marker) => marker,
    };

    /// <summary>Writes the expression that turns a column into the text of <see cref="Format"/>.</summary>
    /// <param name="column">Quoted column.</param>
    /// <param name="isEarth">Whether the column holds places on the earth instead of a plane.</param>
    /// <returns>The expression, which is null for a missing value.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Text(string column, bool isEarth) => string.Create(
        CultureInfo.InvariantCulture,
        $"CASE {column}.STSrid WHEN {(isEarth ? DefaultEarth : 0)} THEN N'' ELSE N'{SystemWord}' + CONVERT(nvarchar(11), {column}.STSrid) + N';' END + CONVERT({SqlServerTypes.Text}, {column})");

    /// <summary>Gives a value a type.</summary>
    /// <param name="sql">Literal or marker.</param>
    /// <param name="type">Type.</param>
    /// <returns>The expression.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Cast(string sql, string type) => $"CAST({sql} AS {type})";

    /// <summary>Reads a whole number.</summary>
    /// <param name="rest">Bytes that are not read yet.</param>
    /// <returns>The number.</returns>
    private static int Next(ref ReadOnlySpan<byte> rest)
    {
        var value = BinaryPrimitives.ReadInt32LittleEndian(rest);
        rest = rest[sizeof(int)..];
        return value;
    }

    /// <summary>Reads the length of a list, which cannot have more entries than bytes follow.</summary>
    /// <param name="rest">Bytes that are not read yet.</param>
    /// <returns>The length.</returns>
    private static int Count(ref ReadOnlySpan<byte> rest)
    {
        var count = Next(ref rest);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, rest.Length);
        return count;
    }

    /// <summary>Reads a kind.</summary>
    /// <param name="rest">Bytes that are not read yet.</param>
    /// <returns>The kind.</returns>
    private static int Kind(ref ReadOnlySpan<byte> rest)
    {
        var value = rest[0];
        rest = rest[1..];
        return value;
    }

    /// <summary>Reads the points.</summary>
    /// <param name="rest">Bytes that are not read yet.</param>
    /// <param name="count">Number of points.</param>
    /// <param name="isEarth">Whether the first number is the degrees north.</param>
    /// <param name="properties">Properties of the shape.</param>
    /// <returns>The coordinates of each point. Missing ones are not numbers.</returns>
    private static double[][] Points(ref ReadOnlySpan<byte> rest, int count, bool isEarth, int properties)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, rest.Length / (NumberBytes + NumberBytes));
        var result = new double[count][];
        for (var index = 0; index < count; index++)
        {
            var (first, second) = (Coordinate(ref rest), Coordinate(ref rest));
            result[index] = isEarth ? [second, first, double.NaN, double.NaN] : [first, second, double.NaN, double.NaN];
        }

        foreach (var (property, position) in ((int, int)[])[(HasHeights, HasMeasures), (HasMeasures, HasMeasures + 1)])
        {
            for (var index = 0; (properties & property) != 0 && index < count; index++)
            {
                result[index][position] = Coordinate(ref rest);
            }
        }

        return result;
    }

    /// <summary>Reads a coordinate.</summary>
    /// <param name="rest">Bytes that are not read yet.</param>
    /// <returns>The coordinate.</returns>
    private static double Coordinate(ref ReadOnlySpan<byte> rest)
    {
        var value = BinaryPrimitives.ReadDoubleLittleEndian(rest);
        rest = rest[NumberBytes..];
        return value;
    }

    /// <summary>Reports whether a part consists of lines and arcs.</summary>
    /// <returns>Whether the text would not be complete.</returns>
    private bool HasUnknownCurve() =>
        Array.Exists(_shapes, static shape => shape.Kind is CompoundCurve or 0 || shape.Kind >= Names.Length) || (_hasCurves && Array.Exists(_figures, static figure => figure.Kind == Composite));

    /// <summary>Writes a shape.</summary>
    /// <param name="text">Destination.</param>
    /// <param name="index">Position of the shape.</param>
    /// <param name="isNamed">Whether its name is written.</param>
    /// <returns>The destination.</returns>
    private StringBuilder Write(StringBuilder text, int index, bool isNamed)
    {
        var (_, figure, kind) = _shapes[index];
        _ = text.Append(isNamed ? Names[kind] : string.Empty);
        if (kind == FullGlobe)
        {
            return text;
        }

        _ = text.Append(isNamed ? " " : string.Empty);
        if (kind is >= FirstCollection and <= LastCollection)
        {
            return Array.Exists(_shapes, shape => shape.Parent == index) ? WriteChildren(text.Append('('), index, kind == LastCollection).Append(')') : text.Append(Empty);
        }

        if (figure < 0)
        {
            return text.Append(Empty);
        }

        return kind is Polygon or CurvePolygon ? WriteRings(text.Append('('), index, kind == CurvePolygon).Append(')') : WriteFigure(text, figure);
    }

    /// <summary>Writes the rings of a polygon.</summary>
    /// <param name="text">Destination.</param>
    /// <param name="index">Position of the shape.</param>
    /// <param name="isCurved">Whether the rings can be arcs, which are named.</param>
    /// <returns>The destination.</returns>
    private StringBuilder WriteRings(StringBuilder text, int index, bool isCurved)
    {
        var first = _shapes[index].Figure;
        var end = End(index);
        for (var ring = first; ring < end; ring++)
        {
            _ = text.Append(ring == first ? string.Empty : ", ").Append(isCurved && _figures[ring].Kind == Arc ? "CIRCULARSTRING " : string.Empty);
            _ = WriteFigure(text, ring);
        }

        return text;
    }

    /// <summary>Writes the shapes of a collection.</summary>
    /// <param name="text">Destination.</param>
    /// <param name="parent">Position of the collection.</param>
    /// <param name="isNamed">Whether each shape has a name.</param>
    /// <returns>The destination.</returns>
    private StringBuilder WriteChildren(StringBuilder text, int parent, bool isNamed)
    {
        var isFirst = true;
        for (var index = parent + 1; index < _shapes.Length; index++)
        {
            if (_shapes[index].Parent != parent)
            {
                continue;
            }

            _ = Write(text.Append(isFirst ? string.Empty : ", "), index, isNamed);
            isFirst = false;
        }

        return text;
    }

    /// <summary>Finds the end of the figures of a shape.</summary>
    /// <param name="index">Position of the shape.</param>
    /// <returns>Position after its last figure.</returns>
    private int End(int index)
    {
        for (var next = index + 1; next < _shapes.Length; next++)
        {
            if (_shapes[next].Figure >= 0)
            {
                return _shapes[next].Figure;
            }
        }

        return _figures.Length;
    }

    /// <summary>Writes the points of a figure.</summary>
    /// <param name="text">Destination.</param>
    /// <param name="index">Position of the figure.</param>
    /// <returns>The destination.</returns>
    private StringBuilder WriteFigure(StringBuilder text, int index)
    {
        var end = index + 1 < _figures.Length ? _figures[index + 1].Start : _points.Length;
        for (var point = _figures[index].Start; point < end; point++)
        {
            var values = _points[point];
            var count = Array.FindLastIndex(values, static value => !double.IsNaN(value)) + 1;
            _ = text.Append(point == _figures[index].Start ? "(" : ", ");
            for (var part = 0; part < count; part++)
            {
                _ = text.Append(part == 0 ? string.Empty : " ").Append(double.IsNaN(values[part]) ? "NULL" : values[part].ToString(CultureInfo.InvariantCulture));
            }
        }

        return text.Append(')');
    }
}
