// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.UI.Data.Guides;

/// <summary>Describes maps in words, so that they can also be understood without seeing them.</summary>
internal static class MapText
{
    /// <summary>Decimal places within a small region.</summary>
    private const int ExactDigits = 5;

    /// <summary>Decimal places within a large region.</summary>
    private const int ShortDigits = 2;

    /// <summary>Describes what a map shows.</summary>
    /// <param name="layer">Shapes.</param>
    /// <returns>Some short sentences.</returns>
    internal static string Summary(MapLayer layer)
    {
        if (layer.Shapes.Count == 0)
        {
            return "No row has a position.";
        }

        Span<int> counts = stackalloc int[(int)ShapeKind.Area + 1];
        foreach (var shape in layer.Shapes)
        {
            counts[(int)shape.Kind]++;
        }

        var kinds = new List<string>();
        Add(kinds, counts[(int)ShapeKind.Point], "point");
        Add(kinds, counts[(int)ShapeKind.Line], "line");
        Add(kinds, counts[(int)ShapeKind.Area], "area");
        var (bounds, isEarth) = (layer.Bounds, layer.Bounds.IsEarth);
        var digits = bounds.Right - bounds.Left < 1 && bounds.Top - bounds.Bottom < 1 ? ExactDigits : ShortDigits;
        var first = Position(new(Math.Round(bounds.Left, digits), Math.Round(bounds.Bottom, digits)), isEarth);
        var last = Position(new(Math.Round(bounds.Right, digits), Math.Round(bounds.Top, digits)), isEarth);
        var place = first == last ? $"at {first}" : $"between {first} and {last}";
        var missing = layer.Read - layer.Shapes.Count;
        var without = missing == 0 ? string.Empty : $" {missing:N0} without a position.";
        var sample = layer.IsSample ? $" The map shows {layer.Read:N0} of {layer.Rows:N0} rows." : string.Empty;
        return $"{QuestionText.List(kinds)} {place}.{without}{sample}";
    }

    /// <summary>Describes a position.</summary>
    /// <param name="point">Position of the data.</param>
    /// <param name="isEarth">Whether the values are degrees.</param>
    /// <returns>Text such as 59.91° N, 10.75° E.</returns>
    internal static string Position(in MapPoint point, bool isEarth) => isEarth
        ? $"{Vertical(point.Y, true)}, {Horizontal(point.X, true)}"
        : $"{Horizontal(point.X, false)}, {Vertical(point.Y, false)}";

    /// <summary>Describes a horizontal value.</summary>
    /// <param name="value">Value.</param>
    /// <param name="isEarth">Whether it is in degrees.</param>
    /// <returns>Text such as 10.75° E.</returns>
    internal static string Horizontal(double value, bool isEarth) => isEarth ? Degrees(value, "E", "W") : Number(value);

    /// <summary>Describes a vertical value.</summary>
    /// <param name="value">Value.</param>
    /// <param name="isEarth">Whether it is in degrees.</param>
    /// <returns>Text such as 59.91° N.</returns>
    internal static string Vertical(double value, bool isEarth) => isEarth ? Degrees(value, "N", "S") : Number(value);

    /// <summary>Adds a number of shapes.</summary>
    /// <param name="kinds">Destination.</param>
    /// <param name="count">Number.</param>
    /// <param name="name">Name of one shape.</param>
    private static void Add(List<string> kinds, int count, string name)
    {
        if (count != 0)
        {
            kinds.Add(count == 1 ? $"1 {name}" : $"{count.ToString("N0", CultureInfo.CurrentCulture)} {name}s");
        }
    }

    /// <summary>Describes degrees.</summary>
    /// <param name="value">Degrees.</param>
    /// <param name="positive">Direction of positive degrees.</param>
    /// <param name="negative">Direction of negative degrees.</param>
    /// <returns>Display text.</returns>
    private static string Degrees(double value, string positive, string negative)
    {
        var text = Number(Math.Abs(value));
        return text == "0" ? "0°" : $"{text}° {(value < 0 ? negative : positive)}";
    }

    /// <summary>Shortens a number.</summary>
    /// <param name="value">Number.</param>
    /// <returns>Display text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Number(double value) => value.ToString("#,0.#####", CultureInfo.CurrentCulture);
}
