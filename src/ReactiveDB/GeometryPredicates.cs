// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Exact planar predicates using vertical decomposition of a segment arrangement.</summary>
internal static class GeometryPredicates
{
    /// <summary>The divisor for midpoint and mod-two boundary arithmetic.</summary>
    private const int Two = 2;

    /// <summary>Tests intersection or containment in the XY plane.</summary>
    /// <param name="first">The containing or first geometry.</param>
    /// <param name="second">The contained or second geometry.</param>
    /// <param name="contains">Whether containment is requested.</param>
    /// <returns>The requested relationship.</returns>
    internal static bool Evaluate(ManagedGeometry first, ManagedGeometry second, bool contains)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        var left = Shape.Create(first);
        if (second.Kind == GeometryKind.Point)
        {
            return LocatePoint(left, second, contains);
        }

        return !contains && first.Kind == GeometryKind.Point
            ? LocatePoint(Shape.Create(second), first, false)
            : Relate(left, Shape.Create(second), contains);
    }

    /// <summary>Tests a relationship on all dimensions of the exact segment arrangement.</summary>
    /// <param name="left">The containing or first shape.</param>
    /// <param name="right">The contained or second shape.</param>
    /// <param name="contains">Whether containment is requested.</param>
    /// <returns>The requested relationship.</returns>
    private static bool Relate(Shape left, Shape right, bool contains)
    {
        List<Segment> segments = [];
        SortedSet<Position> vertices = [];
        left.Collect(segments, vertices);
        right.Collect(segments, vertices);
        AddCrossings(segments, vertices);
        var interior = false;
        foreach (var sample in Samples(segments, vertices))
        {
            SqlQueryScope.Check();
            var rightLocation = right.Locate(sample);
            if (rightLocation == 0)
            {
                continue;
            }

            var leftLocation = left.Locate(sample);
            if (!contains && leftLocation != 0)
            {
                return true;
            }

            if (contains && leftLocation == 0)
            {
                return false;
            }

            interior |= leftLocation == 1 && rightLocation == 1;
        }

        return contains && interior;
    }

    /// <summary>Classifies point queries without constructing a complete arrangement.</summary>
    /// <param name="shape">The exact geometry.</param>
    /// <param name="point">The point operand.</param>
    /// <param name="contains">Whether an interior location is required.</param>
    /// <returns>The relationship.</returns>
    private static bool LocatePoint(Shape shape, ManagedGeometry point, bool contains)
    {
        if (point.Coordinates.IsEmpty)
        {
            return false;
        }

        var coordinate = point.Coordinates[0];
        var location = shape.Locate(new(Number.FromDouble(coordinate.X), Number.FromDouble(coordinate.Y)));
        return contains ? location == 1 : location != 0;
    }

    /// <summary>Adds proper segment intersections to the arrangement vertices.</summary>
    /// <param name="segments">The arrangement edges.</param>
    /// <param name="vertices">The arrangement vertices.</param>
    private static void AddCrossings(List<Segment> segments, SortedSet<Position> vertices)
    {
        for (var first = 0; first < segments.Count; first++)
        {
            SqlQueryScope.Check();
            var a = segments[first];
            var direction = a.End.Subtract(a.Start);
            for (var second = first + 1; second < segments.Count; second++)
            {
                var b = segments[second];
                var other = b.End.Subtract(b.Start);
                var denominator = Cross(direction, other);
                if (denominator.Sign == 0)
                {
                    continue;
                }

                var offset = b.Start.Subtract(a.Start);
                var along = Cross(offset, other).Divide(denominator);
                var across = Cross(offset, direction).Divide(denominator);
                if (along.InUnitInterval && across.InUnitInterval)
                {
                    _ = vertices.Add(a.Start.Add(direction.Scale(along)));
                }
            }
        }
    }

    /// <summary>Visits vertices and representatives of every open arrangement edge and face.</summary>
    /// <param name="segments">The arrangement edges.</param>
    /// <param name="vertices">The complete arrangement vertices.</param>
    /// <returns>The exact sample positions.</returns>
    private static IEnumerable<Position> Samples(List<Segment> segments, SortedSet<Position> vertices)
    {
        foreach (var vertex in vertices)
        {
            yield return vertex;
        }

        foreach (var segment in segments)
        {
            SqlQueryScope.Check();
            Position? previous = null;
            foreach (var vertex in vertices)
            {
                if (!segment.Covers(vertex))
                {
                    continue;
                }

                if (previous is { } start)
                {
                    yield return start.Midpoint(vertex);
                }

                previous = vertex;
            }
        }

        foreach (var face in Faces(segments, vertices))
        {
            yield return face;
        }
    }

    /// <summary>Visits a representative inside each bounded face of the arrangement.</summary>
    /// <param name="segments">The arrangement edges.</param>
    /// <param name="vertices">The arrangement vertices.</param>
    /// <returns>The face representatives.</returns>
    private static IEnumerable<Position> Faces(List<Segment> segments, SortedSet<Position> vertices)
    {
        SortedSet<Number> columns = [];
        foreach (var vertex in vertices)
        {
            _ = columns.Add(vertex.X);
        }

        Number? previousX = null;
        foreach (var column in columns)
        {
            if (previousX is { } startX)
            {
                var x = startX.Midpoint(column);
                Number? previousY = null;
                foreach (var y in Crossings(segments, x))
                {
                    if (previousY is { } startY)
                    {
                        yield return new(x, startY.Midpoint(y));
                    }

                    previousY = y;
                }
            }

            previousX = column;
        }
    }

    /// <summary>Finds edge intersections with a vertical slab midpoint.</summary>
    /// <param name="segments">The arrangement edges.</param>
    /// <param name="x">The midpoint, distinct from every vertex X.</param>
    /// <returns>The ordered crossing ordinates.</returns>
    private static SortedSet<Number> Crossings(List<Segment> segments, in Number x)
    {
        SqlQueryScope.Check();
        SortedSet<Number> crossings = [];
        foreach (var segment in segments)
        {
            if (!Between(x, segment.Start.X, segment.End.X))
            {
                continue;
            }

            // A slab midpoint differs from every vertex X, excluding vertical edges.
            var fraction = x.Subtract(segment.Start.X).Divide(segment.End.X.Subtract(segment.Start.X));
            _ = crossings.Add(segment.Start.Y.Add(segment.End.Y.Subtract(segment.Start.Y).Multiply(fraction)));
        }

        return crossings;
    }

    /// <summary>Computes a signed two-dimensional cross product.</summary>
    /// <param name="first">The first vector.</param>
    /// <param name="second">The second vector.</param>
    /// <returns>The exact determinant.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Number Cross(in Position first, in Position second) => first.X.Multiply(second.Y).Subtract(first.Y.Multiply(second.X));

    /// <summary>Tests a closed interval independent of endpoint order.</summary>
    /// <param name="value">The tested ordinate.</param>
    /// <param name="first">The first endpoint.</param>
    /// <param name="second">The second endpoint.</param>
    /// <returns>Whether the interval includes the value.</returns>
    private static bool Between(in Number value, in Number first, in Number second) =>
        (value.CompareTo(first) >= 0 && value.CompareTo(second) <= 0)
        || (value.CompareTo(second) >= 0 && value.CompareTo(first) <= 0);

    /// <summary>An exact closed segment.</summary>
    /// <param name="Start">The start position.</param>
    /// <param name="End">The end position.</param>
    private readonly record struct Segment(Position Start, Position End)
    {
        /// <summary>Tests segment membership.</summary>
        /// <param name="point">The tested position.</param>
        /// <returns>Whether the segment includes the position.</returns>
        internal bool Covers(in Position point) => Cross(End.Subtract(Start), point.Subtract(Start)).Sign == 0
            && Between(point.X, Start.X, End.X) && Between(point.Y, Start.Y, End.Y);
    }

    /// <summary>An exact position ordered lexicographically.</summary>
    /// <param name="X">The horizontal ordinate.</param>
    /// <param name="Y">The vertical ordinate.</param>
    private readonly record struct Position(Number X, Number Y) : IComparable<Position>
    {
        /// <inheritdoc/>
        public int CompareTo(Position other)
        {
            var x = X.CompareTo(other.X);
            return x == 0 ? Y.CompareTo(other.Y) : x;
        }

        /// <summary>Adds a vector.</summary>
        /// <param name="other">The vector.</param>
        /// <returns>The sum.</returns>
        internal Position Add(in Position other) => new(X.Add(other.X), Y.Add(other.Y));

        /// <summary>Subtracts a vector.</summary>
        /// <param name="other">The vector.</param>
        /// <returns>The difference.</returns>
        internal Position Subtract(in Position other) => new(X.Subtract(other.X), Y.Subtract(other.Y));

        /// <summary>Multiplies by a scalar.</summary>
        /// <param name="factor">The scalar.</param>
        /// <returns>The scaled vector.</returns>
        internal Position Scale(in Number factor) => new(X.Multiply(factor), Y.Multiply(factor));

        /// <summary>Finds an exact midpoint.</summary>
        /// <param name="other">The second position.</param>
        /// <returns>The midpoint.</returns>
        internal Position Midpoint(in Position other) => new(X.Midpoint(other.X), Y.Midpoint(other.Y));
    }

    /// <summary>A reduced rational with a positive denominator.</summary>
    /// <param name="Numerator">The numerator.</param>
    /// <param name="Denominator">The denominator.</param>
    private readonly record struct Number(BigInteger Numerator, BigInteger Denominator) : IComparable<Number>
    {
        /// <summary>Gets the sign.</summary>
        internal int Sign => Numerator.Sign;

        /// <summary>Gets whether the closed unit interval includes the value.</summary>
        internal bool InUnitInterval => Sign >= 0 && Numerator <= Denominator;

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int CompareTo(Number other) => (Numerator * other.Denominator).CompareTo(other.Numerator * Denominator);

        /// <summary>Converts a binary64 ordinate without rounding.</summary>
        /// <param name="value">The ordinate.</param>
        /// <returns>The exact value.</returns>
        /// <exception cref="FormatException">The ordinate is not finite.</exception>
        internal static Number FromDouble(double value)
        {
            if (!double.IsFinite(value))
            {
                throw new FormatException("Spatial predicates require finite XY coordinates.");
            }

            var bits = BitConverter.DoubleToInt64Bits(value);
            var exponent = (int)((bits >> 52) & 0x7ff);
            var significand = new BigInteger(bits & 0x000fffffffffffffL);
            if (exponent != 0)
            {
                significand += BigInteger.One << 52;
            }

            const int subnormalExponent = -1074;
            const int significandBias = 1075;
            var shift = exponent == 0 ? subnormalExponent : exponent - significandBias;
            var numerator = bits < 0 ? -significand : significand;
            return shift >= 0 ? Create(numerator << shift, BigInteger.One) : Create(numerator, BigInteger.One << -shift);
        }

        /// <summary>Adds a rational.</summary>
        /// <param name="other">The addend.</param>
        /// <returns>The sum.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal Number Add(in Number other) => Create((Numerator * other.Denominator) + (other.Numerator * Denominator), Denominator * other.Denominator);

        /// <summary>Subtracts a rational.</summary>
        /// <param name="other">The subtrahend.</param>
        /// <returns>The difference.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal Number Subtract(in Number other) => Create((Numerator * other.Denominator) - (other.Numerator * Denominator), Denominator * other.Denominator);

        /// <summary>Multiplies by a rational.</summary>
        /// <param name="other">The factor.</param>
        /// <returns>The product.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal Number Multiply(in Number other) => Create(Numerator * other.Numerator, Denominator * other.Denominator);

        /// <summary>Divides by a nonzero rational.</summary>
        /// <param name="other">The divisor.</param>
        /// <returns>The quotient.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal Number Divide(in Number other) => Create(Numerator * other.Denominator, Denominator * other.Numerator);

        /// <summary>Finds an exact midpoint.</summary>
        /// <param name="other">The second endpoint.</param>
        /// <returns>The midpoint.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal Number Midpoint(in Number other) => Create((Numerator * other.Denominator) + (other.Numerator * Denominator), Two * Denominator * other.Denominator);

        /// <summary>Reduces a fraction and normalizes the denominator sign.</summary>
        /// <param name="numerator">The numerator.</param>
        /// <param name="denominator">The nonzero denominator.</param>
        /// <returns>The canonical rational.</returns>
        private static Number Create(BigInteger numerator, BigInteger denominator)
        {
            var divisor = BigInteger.GreatestCommonDivisor(numerator, denominator) * denominator.Sign;
            return new(numerator / divisor, denominator / divisor);
        }
    }

    /// <summary>A geometry converted to exact coordinates.</summary>
    /// <param name="kind">The geometry kind.</param>
    /// <param name="positions">The exact positions.</param>
    /// <param name="children">The components or rings.</param>
    private sealed class Shape(GeometryKind kind, Position[] positions, Shape[] children)
    {
        /// <summary>The shape kind.</summary>
        private readonly GeometryKind _kind = kind;

        /// <summary>The exact coordinate sequence.</summary>
        private readonly Position[] _positions = positions;

        /// <summary>The components or rings.</summary>
        private readonly Shape[] _children = children;

        /// <summary>Converts finite binary coordinates without rounding.</summary>
        /// <param name="geometry">The source shape.</param>
        /// <returns>The exact shape.</returns>
        internal static Shape Create(ManagedGeometry geometry)
        {
            var points = new Position[geometry.Coordinates.Length];
            for (var index = 0; index < points.Length; index++)
            {
                var coordinate = geometry.Coordinates[index];
                points[index] = new(Number.FromDouble(coordinate.X), Number.FromDouble(coordinate.Y));
            }

            var components = new Shape[geometry.Children.Length];
            for (var index = 0; index < components.Length; index++)
            {
                components[index] = Create(geometry.Children[index]);
            }

            return new(geometry.Kind, points, components);
        }

        /// <summary>Collects edges and isolated positions.</summary>
        /// <param name="segments">The segment destination.</param>
        /// <param name="vertices">The vertex destination.</param>
        internal void Collect(List<Segment> segments, SortedSet<Position> vertices)
        {
            foreach (var position in _positions)
            {
                _ = vertices.Add(position);
            }

            for (var index = 1; index < _positions.Length; index++)
            {
                segments.Add(new(_positions[index - 1], _positions[index]));
            }

            foreach (var child in _children)
            {
                child.Collect(segments, vertices);
            }
        }

        /// <summary>Classifies exterior (0), interior (1) or boundary (-1).</summary>
        /// <param name="point">The exact sample.</param>
        /// <returns>The location.</returns>
        internal int Locate(in Position point) => _kind switch
        {
            GeometryKind.Point => _positions.Contains(point) ? 1 : 0,
            GeometryKind.LineString => LocateLine(point),
            GeometryKind.Polygon => LocatePolygon(point),
            GeometryKind.MultiLineString => LocateMultiLine(point),
            _ => LocateComponents(point),
        };

        /// <summary>Classifies the union of component interiors and boundaries.</summary>
        /// <param name="point">The sample position.</param>
        /// <returns>The location.</returns>
        private int LocateComponents(in Position point)
        {
            var result = 0;
            foreach (var child in _children)
            {
                var location = child.Locate(point);
                if (location == 1)
                {
                    return 1;
                }

                result = Math.Min(result, location);
            }

            return result;
        }

        /// <summary>Applies the mod-two boundary rule to a multipart path.</summary>
        /// <param name="point">The sample position.</param>
        /// <returns>The location.</returns>
        private int LocateMultiLine(in Position point)
        {
            var present = false;
            var endpoints = 0;
            foreach (var line in _children)
            {
                present |= line.LocateLine(point) != 0;
                endpoints += line.CountEndpoints(point);
            }

            if (!present)
            {
                return 0;
            }

            return endpoints % Two == 0 ? 1 : -1;
        }

        /// <summary>Classifies a path with the mod-two endpoint boundary rule.</summary>
        /// <param name="point">The sample position.</param>
        /// <returns>The location.</returns>
        private int LocateLine(in Position point)
        {
            for (var index = 1; index < _positions.Length; index++)
            {
                if (new Segment(_positions[index - 1], _positions[index]).Covers(point))
                {
                    return CountEndpoints(point) % Two == 0 ? 1 : -1;
                }
            }

            return 0;
        }

        /// <summary>Counts matching endpoints, including closed paths.</summary>
        /// <param name="point">The sample position.</param>
        /// <returns>The matching endpoint count.</returns>
        private int CountEndpoints(in Position point) => _positions.Length == 0
            ? 0
            : (_positions[0] == point ? 1 : 0) + (_positions[^1] == point ? 1 : 0);

        /// <summary>Classifies a polygon while preserving hole membership.</summary>
        /// <param name="point">The sample position.</param>
        /// <returns>The location.</returns>
        private int LocatePolygon(in Position point)
        {
            if (_children.Length == 0)
            {
                return 0;
            }

            var shell = _children[0].LocateRing(point);
            if (shell != 1)
            {
                return shell;
            }

            for (var index = 1; index < _children.Length; index++)
            {
                var hole = _children[index].LocateRing(point);
                if (hole != 0)
                {
                    return hole == -1 ? -1 : 0;
                }
            }

            return 1;
        }

        /// <summary>Classifies a ring with half-open ray crossing.</summary>
        /// <param name="point">The sample position.</param>
        /// <returns>The location.</returns>
        private int LocateRing(in Position point)
        {
            var inside = false;
            for (var index = 1; index < _positions.Length; index++)
            {
                var first = _positions[index - 1];
                var second = _positions[index];
                if (new Segment(first, second).Covers(point))
                {
                    return -1;
                }

                if ((first.Y.CompareTo(point.Y) > 0) != (second.Y.CompareTo(point.Y) > 0)
                    && (Cross(second.Subtract(first), point.Subtract(first)).Sign > 0) == (second.Y.CompareTo(first.Y) > 0))
                {
                    inside = !inside;
                }
            }

            return inside ? 1 : 0;
        }
    }
}
