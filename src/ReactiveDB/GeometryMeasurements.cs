// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Computes planar measurements of managed simple features.</summary>
internal static class GeometryMeasurements
{
    /// <summary>Selects polygon area.</summary>
    private const int AreaMode = 0;

    /// <summary>Selects line length.</summary>
    private const int LengthMode = 1;

    /// <summary>Selects polygon boundary length.</summary>
    private const int PerimeterMode = 2;

    /// <summary>Converts a doubled signed area to an unsigned area.</summary>
    private const double Half = 0.5;

    /// <summary>Computes polygon area, subtracting holes and summing collections.</summary>
    /// <param name="geometry">The geometry.</param>
    /// <param name="cancellationToken">Cancellation notification.</param>
    /// <returns>The area in squared coordinate units.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static double Area(ManagedGeometry geometry, CancellationToken cancellationToken) => Measure(geometry, AreaMode, cancellationToken);

    /// <summary>Computes the total length of line components.</summary>
    /// <param name="geometry">The geometry.</param>
    /// <param name="cancellationToken">Cancellation notification.</param>
    /// <returns>The line length in coordinate units.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static double Length(ManagedGeometry geometry, CancellationToken cancellationToken) => Measure(geometry, LengthMode, cancellationToken);

    /// <summary>Computes polygon boundary length, including hole boundaries.</summary>
    /// <param name="geometry">The geometry.</param>
    /// <param name="cancellationToken">Cancellation notification.</param>
    /// <returns>The perimeter in coordinate units.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static double Perimeter(ManagedGeometry geometry, CancellationToken cancellationToken) => Measure(geometry, PerimeterMode, cancellationToken);

    /// <summary>Validates and measures a component.</summary>
    /// <param name="geometry">The component.</param>
    /// <param name="mode">Area, length, or perimeter selector.</param>
    /// <param name="token">Cancellation notification.</param>
    /// <returns>The measurement.</returns>
    private static double Measure(ManagedGeometry geometry, int mode, CancellationToken token)
    {
        Validate(geometry, token);

        var sum = 0.0;
        var correction = 0.0;
        if (geometry.Kind == GeometryKind.LineString && mode == LengthMode)
        {
            return PathLength(geometry, token);
        }

        for (var index = 0; index < geometry.Children.Length; index++)
        {
            var child = geometry.Children[index];
            var value = Measure(child, geometry.Kind == GeometryKind.Polygon ? AreaMode : mode, token);
            if (geometry.Kind == GeometryKind.Polygon)
            {
                value = mode switch
                {
                    AreaMode => RingArea(child, token) * (index == 0 ? 1 : -1),
                    LengthMode => 0,
                    _ => PathLength(child, token),
                };
            }

            Add(ref sum, ref correction, value);
        }

        return Finite(sum);
    }

    /// <summary>Rejects invalid geometry arguments and coordinates.</summary>
    /// <param name="geometry">The geometry to validate.</param>
    /// <param name="token">Cancellation notification.</param>
    /// <exception cref="ArgumentException">The kind or planar coordinates are invalid.</exception>
    private static void Validate(ManagedGeometry geometry, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        token.ThrowIfCancellationRequested();
        if (!Enum.IsDefined(geometry.Kind))
        {
            throw new ArgumentException("Unknown geometry kind.", nameof(geometry));
        }

        foreach (var coordinate in geometry.Coordinates)
        {
            token.ThrowIfCancellationRequested();
            if (!double.IsFinite(coordinate.X) || !double.IsFinite(coordinate.Y))
            {
                throw new ArgumentException("Planar coordinates must be finite.", nameof(geometry));
            }
        }
    }

    /// <summary>Measures path segments with scaled hypotenuses.</summary>
    /// <param name="geometry">The path.</param>
    /// <param name="token">Cancellation notification.</param>
    /// <returns>The path length.</returns>
    private static double PathLength(ManagedGeometry geometry, CancellationToken token)
    {
        var sum = 0.0;
        var correction = 0.0;
        for (var index = 1; index < geometry.Coordinates.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            var previous = geometry.Coordinates[index - 1];
            var current = geometry.Coordinates[index];
            Add(ref sum, ref correction, double.Hypot(current.X - previous.X, current.Y - previous.Y));
        }

        return Finite(sum);
    }

    /// <summary>Measures a ring using translated, compensated triangle determinants.</summary>
    /// <param name="geometry">The ring.</param>
    /// <param name="token">Cancellation notification.</param>
    /// <returns>The unsigned ring area.</returns>
    private static double RingArea(ManagedGeometry geometry, CancellationToken token)
    {
        var sum = 0.0;
        var correction = 0.0;
        if (geometry.Coordinates.IsEmpty)
        {
            return sum;
        }

        var scaleX = 0.0;
        var scaleY = 0.0;
        foreach (var coordinate in geometry.Coordinates)
        {
            token.ThrowIfCancellationRequested();
            scaleX = Math.Max(scaleX, Math.Abs(coordinate.X));
            scaleY = Math.Max(scaleY, Math.Abs(coordinate.Y));
        }

        var exponentX = scaleX == 0 ? 0 : Math.ILogB(scaleX);
        var exponentY = scaleY == 0 ? 0 : Math.ILogB(scaleY);
        var origin = geometry.Coordinates[0];
        var originX = Math.ScaleB(origin.X, -exponentX);
        var originY = Math.ScaleB(origin.Y, -exponentY);
        for (var index = 1; index < geometry.Coordinates.Length - 1; index++)
        {
            token.ThrowIfCancellationRequested();
            var first = geometry.Coordinates[index];
            var second = geometry.Coordinates[index + 1];
            var x = Math.ScaleB(first.X, -exponentX) - originX;
            var y = Math.ScaleB(first.Y, -exponentY) - originY;
            var nextX = Math.ScaleB(second.X, -exponentX) - originX;
            var nextY = Math.ScaleB(second.Y, -exponentY) - originY;
            var product = nextX * y;
            var productError = Math.FusedMultiplyAdd(nextX, y, -product);
            var determinant = Math.FusedMultiplyAdd(x, nextY, -product) - productError;
            Add(ref sum, ref correction, determinant);
        }

        return Finite(Math.ScaleB(Math.Abs(sum) * Half, exponentX + exponentY));
    }

    /// <summary>Adds a finite term with compensation for rounding.</summary>
    /// <param name="sum">Running sum.</param>
    /// <param name="correction">Lost low bits.</param>
    /// <param name="value">Next term.</param>
    private static void Add(ref double sum, ref double correction, double value)
    {
        var adjusted = Finite(value) - correction;
        var next = Finite(sum + adjusted);
        correction = (next - sum) - adjusted;
        sum = next;
    }

    /// <summary>Rejects measurements outside the finite numeric range.</summary>
    /// <param name="value">The computed value.</param>
    /// <returns>The finite value.</returns>
    /// <exception cref="OverflowException">The result is outside the finite numeric range.</exception>
    private static double Finite(double value) => double.IsFinite(value) ? value : throw new OverflowException("Geometry measurement exceeds the finite numeric range.");
}
