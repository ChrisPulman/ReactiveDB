// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Globalization;

namespace ReactiveDB;

/// <summary>Reads and writes simple feature text.</summary>
internal static class WktGeometry
{
    /// <summary>Parses a complete geometry.</summary>
    /// <param name="text">The text.</param>
    /// <param name="cancellationToken">The cancellationToken.</param>
    /// <returns>The result.</returns>
    internal static ManagedGeometry Parse(string text, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        var reader = new Reader(text, cancellationToken);
        var result = reader.Read(null, 0);
        reader.End();
        return result;
    }

    /// <summary>Formats a geometry canonically.</summary>
    /// <param name="geometry">The geometry.</param>
    /// <param name="cancellationToken">The cancellationToken.</param>
    /// <returns>The result.</returns>
    internal static string Format(ManagedGeometry geometry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        return Tagged(geometry, cancellationToken);
    }

    /// <summary>Formats a tagged component.</summary>
    /// <param name="geometry">The geometry.</param>
    /// <param name="token">The token.</param>
    /// <returns>The result.</returns>
    private static string Tagged(ManagedGeometry geometry, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var suffix = geometry.Dimension switch { GeometryDimension.XYZ => " Z", GeometryDimension.XYM => " M", GeometryDimension.XYZM => " ZM", _ => string.Empty };
        return $"{geometry.Kind.ToString().ToUpperInvariant()}{suffix} {Body(geometry, token)}";
    }

    /// <summary>Formats a component body.</summary>
    /// <param name="geometry">The geometry.</param>
    /// <param name="token">The token.</param>
    /// <returns>The result.</returns>
    private static string Body(ManagedGeometry geometry, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (geometry.IsEmpty)
        {
            return "EMPTY";
        }

        var parts = geometry.Kind is GeometryKind.Point or GeometryKind.LineString
            ? geometry.Coordinates.Select(c => Coordinate(c, geometry.Dimension))
            : geometry.Children.Select(c => geometry.Kind == GeometryKind.GeometryCollection ? Tagged(c, token) : Body(c, token));
        return $"({string.Join(", ", parts)})";
    }

    /// <summary>Formats an ordinate tuple.</summary>
    /// <param name="coordinate">The coordinate.</param>
    /// <param name="dimension">The dimension.</param>
    /// <returns>The result.</returns>
    private static string Coordinate(in GeometryCoordinate coordinate, GeometryDimension dimension)
    {
        static string Number(double value) => value.ToString("G17", CultureInfo.InvariantCulture);
        var value = $"{Number(coordinate.X)} {Number(coordinate.Y)}";
        if (dimension is GeometryDimension.XYZ or GeometryDimension.XYZM)
        {
            value = $"{value} {Number(coordinate.Z)}";
        }

        if (dimension is GeometryDimension.XYM or GeometryDimension.XYZM)
        {
            value = $"{value} {Number(coordinate.M)}";
        }

        return value;
    }

    /// <summary>A bounded recursive text reader.</summary>
    /// <param name="text">The text.</param>
    /// <param name="token">The token.</param>
    private sealed class Reader(string text, CancellationToken token)
    {
        /// <summary>Maximum recursive nesting.</summary>
        private const int MaximumDepth = 64;

        /// <summary>The current _offset.</summary>
        private int _offset;

        /// <summary>Reads a tagged geometry.</summary>
        /// <param name="inherited">The inherited.</param>
        /// <param name="depth">The depth.</param>
        /// <returns>The result.</returns>
        internal ManagedGeometry Read(GeometryDimension? inherited, int depth)
        {
            var name = Word();
            var dimension = inherited ?? GeometryDimension.XY;
            foreach (var suffix in new[] { "ZM", "Z", "M" })
            {
                if (!name.EndsWith(suffix, StringComparison.Ordinal))
                {
                    continue;
                }

                name = name[..^suffix.Length];
                dimension = Dimension(suffix);
                break;
            }

            if (!Enum.TryParse<GeometryKind>(name, true, out var kind) || !Enum.IsDefined(kind))
            {
                throw Invalid();
            }

            Space();
            if (HasDimension())
            {
                dimension = Dimension(Word());
            }

            return ReadBody(kind, dimension, depth);
        }

        /// <summary>Checks trailing input.</summary>
        internal void End()
        {
            Space();
            if (_offset != text.Length)
            {
                throw Invalid();
            }
        }

        /// <summary>Reads a dimension keyword.</summary>
        /// <param name="value">The value.</param>
        /// <returns>The result.</returns>
        private static GeometryDimension Dimension(string value) => value switch
        {
            "Z" => GeometryDimension.XYZ,
            "M" => GeometryDimension.XYM,
            "ZM" => GeometryDimension.XYZM,
            _ => throw Invalid(),
        };

        /// <summary>Checks polygon rings.</summary>
        /// <param name="rings">The rings.</param>
        /// <returns>Whether rings are invalid.</returns>
        private static bool InvalidRings(ImmutableArray<ManagedGeometry>.Builder rings)
        {
            foreach (var ring in rings)
            {
                if (!ring.IsEmpty && (ring.Coordinates.Length < 4 || ring.Coordinates[0] != ring.Coordinates[^1]))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Creates a malformed text error.</summary>
        /// <returns>A format error.</returns>
        private static FormatException Invalid() => new("Invalid geometry text.");

        /// <summary>Validates component structure.</summary>
        /// <param name="kind">Shape kind.</param>
        /// <param name="coordinates">Positions.</param>
        /// <param name="children">Members.</param>
        private static void Validate(GeometryKind kind, ImmutableArray<GeometryCoordinate>.Builder coordinates, ImmutableArray<ManagedGeometry>.Builder children)
        {
            if ((kind == GeometryKind.Point && coordinates.Count != 1) || (kind == GeometryKind.LineString && coordinates.Count < 2))
            {
                throw Invalid();
            }

            if (kind == GeometryKind.Polygon && InvalidRings(children))
            {
                throw Invalid();
            }
        }

        /// <summary>Checks for a dimension tag.</summary>
        /// <returns>Whether a tag follows.</returns>
        private bool HasDimension() => _offset < text.Length && text[_offset] is 'Z' or 'z' or 'M' or 'm';

        /// <summary>Reads a component body.</summary>
        /// <param name="kind">The kind.</param>
        /// <param name="dimension">The dimension.</param>
        /// <param name="depth">The depth.</param>
        /// <returns>The result.</returns>
        private ManagedGeometry ReadBody(GeometryKind kind, GeometryDimension dimension, int depth)
        {
            token.ThrowIfCancellationRequested();
            if (depth > MaximumDepth)
            {
                throw Invalid();
            }

            Space();
            if (_offset < text.Length && char.IsLetter(text[_offset]))
            {
                if (Word() != "EMPTY")
                {
                    throw Invalid();
                }

                return new(kind, dimension, [], []);
            }

            Expect('(');
            var coordinates = ImmutableArray.CreateBuilder<GeometryCoordinate>();
            var children = ImmutableArray.CreateBuilder<ManagedGeometry>();
            do
            {
                if (kind is GeometryKind.Point or GeometryKind.LineString)
                {
                    coordinates.Add(ReadCoordinate(dimension));
                }
                else
                {
                    children.Add(ReadChild(kind, dimension, depth));
                }

                Space();
            }
            while (Take(','));
            Expect(')');
            Validate(kind, coordinates, children);

            return new(kind, dimension, coordinates.ToImmutable(), children.ToImmutable());
        }

        /// <summary>Reads a composite member.</summary>
        /// <param name="kind">Parent kind.</param>
        /// <param name="dimension">Layout.</param>
        /// <param name="depth">Depth.</param>
        /// <returns>A member.</returns>
        private ManagedGeometry ReadChild(GeometryKind kind, GeometryDimension dimension, int depth)
        {
            if (kind == GeometryKind.GeometryCollection)
            {
                return Read(dimension, depth + 1);
            }

            var childKind = kind switch
            {
                GeometryKind.MultiPoint => GeometryKind.Point,
                GeometryKind.MultiPolygon => GeometryKind.Polygon,
                _ => GeometryKind.LineString,
            };
            Space();
            return kind == GeometryKind.MultiPoint && _offset < text.Length && text[_offset] != '(' && !char.IsLetter(text[_offset])
                ? new(childKind, dimension, [ReadCoordinate(dimension)], [])
                : ReadBody(childKind, dimension, depth + 1);
        }

        /// <summary>Reads one coordinate tuple.</summary>
        /// <param name="dimension">The dimension.</param>
        /// <returns>The result.</returns>
        private GeometryCoordinate ReadCoordinate(GeometryDimension dimension)
        {
            var x = Number();
            var y = Number();
            var z = dimension is GeometryDimension.XYZ or GeometryDimension.XYZM ? Number() : 0;
            var m = dimension is GeometryDimension.XYM or GeometryDimension.XYZM ? Number() : 0;
            return new(x, y, z, m);
        }

        /// <summary>Reads a finite number.</summary>
        /// <returns>The result.</returns>
        private double Number()
        {
            Space();
            var start = _offset;
            while (_offset < text.Length && !char.IsWhiteSpace(text[_offset]) && text[_offset] is not ',' and not ')')
            {
                _offset++;
            }

            if (!double.TryParse(text.AsSpan(start, _offset - start), NumberStyles.Float, CultureInfo.InvariantCulture, out var result) || !double.IsFinite(result))
            {
                throw Invalid();
            }

            return result;
        }

        /// <summary>Reads a keyword.</summary>
        /// <returns>The result.</returns>
        private string Word()
        {
            Space();
            var start = _offset;
            while (_offset < text.Length && char.IsAsciiLetter(text[_offset]))
            {
                _offset++;
            }

            return text[start.._offset].ToUpperInvariant();
        }

        /// <summary>Consumes whitespace.</summary>
        private void Space()
        {
            token.ThrowIfCancellationRequested();
            while (_offset < text.Length && char.IsWhiteSpace(text[_offset]))
            {
                _offset++;
            }
        }

        /// <summary>Consumes punctuation when present.</summary>
        /// <param name="value">The value.</param>
        /// <returns>The result.</returns>
        private bool Take(char value)
        {
            Space();
            if (_offset >= text.Length || text[_offset] != value)
            {
                return false;
            }

            _offset++;
            return true;
        }

        /// <summary>Requires punctuation.</summary>
        /// <param name="value">The value.</param>
        private void Expect(char value)
        {
            if (!Take(value))
            {
                throw Invalid();
            }
        }
    }
}
