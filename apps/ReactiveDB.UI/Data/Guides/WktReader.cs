// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.UI.Data.Guides;

/// <summary>Reads shapes from text such as POLYGON ((0 0, 1 0, 1 1, 0 0)).</summary>
internal ref struct WktReader
{
    /// <summary>Deepest accepted nesting of collections.</summary>
    private const int MaximumDepth = 16;

    /// <summary>Length of the longest name with its letters for more values.</summary>
    private const int LongestName = 20;

    /// <summary>Receives the coordinates.</summary>
    private readonly ShapeBuilder _builder;

    /// <summary>Text that is not read yet.</summary>
    private ReadOnlySpan<char> _rest;

    /// <summary>Initializes a new instance of the <see cref="WktReader"/> struct.</summary>
    /// <param name="text">Text of the shape.</param>
    /// <param name="builder">Receives the coordinates.</param>
    private WktReader(ReadOnlySpan<char> text, ShapeBuilder builder)
    {
        _rest = text;
        _builder = builder;
    }

    /// <summary>Reads a shape.</summary>
    /// <param name="text">Text, which can start with an SRID.</param>
    /// <param name="builder">Receives the coordinates.</param>
    /// <returns>Whether the complete text is a shape, which can be empty.</returns>
    internal static bool TryRead(ReadOnlySpan<char> text, ShapeBuilder builder)
    {
        if (text.StartsWith("SRID=", StringComparison.OrdinalIgnoreCase) && text.IndexOf(';') is >= 0 and var end)
        {
            text = text[(end + 1)..];
        }

        var reader = new WktReader(text, builder);
        return reader.Shape(0) && reader._rest.Trim().IsEmpty;
    }

    /// <summary>Reads one shape with its name.</summary>
    /// <param name="depth">Nesting.</param>
    /// <returns>Whether it is valid.</returns>
    private bool Shape(int depth)
    {
        Span<char> upper = stackalloc char[LongestName];
        var name = Word();
        if (name.IsEmpty || name.Length > upper.Length || depth > MaximumDepth)
        {
            return false;
        }

        // The letters Z and M tell about more values of each point, which a map does not show.
        ReadOnlySpan<char> more = "ZM";
        var kind = upper[..name.ToUpperInvariant(upper)].TrimEnd(more);
        var next = Word();
        if (next.TrimStart("ZMzm").IsEmpty)
        {
            next = Word();
        }

        return next.IsEmpty ? Content(kind, depth) : next.Equals("EMPTY", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Reads the coordinates after the name of a shape.</summary>
    /// <param name="kind">Name in capital letters.</param>
    /// <param name="depth">Nesting.</param>
    /// <returns>Whether they are valid.</returns>
    private bool Content(scoped ReadOnlySpan<char> kind, int depth) => kind switch
    {
        "POINT" or "MULTIPOINT" => Points(ShapeKind.Point, false),
        "LINESTRING" => Points(ShapeKind.Line, false),
        "POLYGON" => Polygon(),
        "MULTILINESTRING" => Lines(),
        "MULTIPOLYGON" => Polygons(),
        "GEOMETRYCOLLECTION" => Collection(depth),
        _ => false,
    };

    /// <summary>Reads coordinates in parentheses. Each point can have its own parentheses.</summary>
    /// <param name="kind">How they are drawn.</param>
    /// <param name="isHole">Whether they are a hole.</param>
    /// <returns>Whether they are valid.</returns>
    private bool Points(ShapeKind kind, bool isHole)
    {
        if (!Take('('))
        {
            return false;
        }

        do
        {
            var isNested = Take('(');
            if (!Point() || (isNested && !Take(')')))
            {
                return false;
            }
        }
        while (Take(','));

        _builder.Close(kind, isHole);
        return Take(')');
    }

    /// <summary>Reads the values of one point.</summary>
    /// <returns>Whether at least two of them are valid.</returns>
    private bool Point()
    {
        if (!Number(out var x) || !Number(out var y))
        {
            return false;
        }

        _builder.Add(x, y);
        while (Number(out _))
        {
            // Heights and measures are not drawn.
        }

        return true;
    }

    /// <summary>Reads several lines.</summary>
    /// <returns>Whether they are valid.</returns>
    private bool Lines()
    {
        if (!Take('('))
        {
            return false;
        }

        do
        {
            if (!Points(ShapeKind.Line, false))
            {
                return false;
            }
        }
        while (Take(','));

        return Take(')');
    }

    /// <summary>Reads the outer ring and the holes of an area.</summary>
    /// <returns>Whether they are valid.</returns>
    private bool Polygon()
    {
        if (!Take('('))
        {
            return false;
        }

        var isHole = false;
        do
        {
            if (!Points(ShapeKind.Area, isHole))
            {
                return false;
            }

            isHole = true;
        }
        while (Take(','));

        return Take(')');
    }

    /// <summary>Reads several areas.</summary>
    /// <returns>Whether they are valid.</returns>
    private bool Polygons()
    {
        if (!Take('('))
        {
            return false;
        }

        do
        {
            if (!Polygon())
            {
                return false;
            }
        }
        while (Take(','));

        return Take(')');
    }

    /// <summary>Reads different shapes.</summary>
    /// <param name="depth">Nesting.</param>
    /// <returns>Whether they are valid.</returns>
    private bool Collection(int depth)
    {
        if (!Take('('))
        {
            return false;
        }

        do
        {
            if (!Shape(depth + 1))
            {
                return false;
            }
        }
        while (Take(','));

        return Take(')');
    }

    /// <summary>Reads letters.</summary>
    /// <returns>The word, or nothing.</returns>
    private ReadOnlySpan<char> Word()
    {
        _rest = _rest.TrimStart();
        var length = 0;
        while (length < _rest.Length && char.IsAsciiLetter(_rest[length]))
        {
            length++;
        }

        var word = _rest[..length];
        _rest = _rest[length..];
        return word;
    }

    /// <summary>Reads a sign.</summary>
    /// <param name="sign">Expected character.</param>
    /// <returns>Whether it is the next one.</returns>
    private bool Take(char sign)
    {
        _rest = _rest.TrimStart();
        if (_rest.IsEmpty || _rest[0] != sign)
        {
            return false;
        }

        _rest = _rest[1..];
        return true;
    }

    /// <summary>Reads a number.</summary>
    /// <param name="value">Number.</param>
    /// <returns>Whether there is one.</returns>
    private bool Number(out double value)
    {
        _rest = _rest.TrimStart();
        var length = _rest.IndexOfAny(" ,()");
        var text = length < 0 ? _rest : _rest[..length];
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
        {
            return false;
        }

        _rest = _rest[text.Length..];
        return true;
    }
}
