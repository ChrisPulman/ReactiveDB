// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Computes compensated cross products across finite component magnitudes.</summary>
internal static partial class SqlVector
{
    /// <summary>Computes the oriented cross product of three-component vectors.</summary>
    /// <param name="left">First vector.</param>
    /// <param name="right">Second vector.</param>
    /// <returns>Read-only result, or SQL null.</returns>
    /// <exception cref="FormatException">Invalid vector size or component.</exception>
    internal static object? Cross(object? left, object? right)
    {
        if (left is null || right is null)
        {
            return null;
        }

        const int dimensions = 3;
        const int last = 2;
        var a = SqlList.List(left);
        var b = SqlList.List(right);
        if (a.Count != dimensions || b.Count != dimensions)
        {
            throw new FormatException("Cross products require three components.");
        }

        var ax = Number(a[0]);
        var ay = Number(a[1]);
        var az = Number(a[last]);
        var bx = Number(b[0]);
        var by = Number(b[1]);
        var bz = Number(b[last]);
        return Array.AsReadOnly<object?>([CrossDeterminant(ay, bz, az, by), CrossDeterminant(az, bx, ax, bz), CrossDeterminant(ax, by, ay, bx)]);
    }

    /// <summary>Subtracts two products with compensated rounding and shared binary scaling.</summary>
    /// <param name="a">First product left factor.</param>
    /// <param name="b">First product right factor.</param>
    /// <param name="c">Second product left factor.</param>
    /// <param name="d">Second product right factor.</param>
    /// <returns>The compensated determinant, preserving nonfinite arithmetic behavior.</returns>
    private static double CrossDeterminant(double a, double b, double c, double d)
    {
        if (!double.IsFinite(a) || !double.IsFinite(b) || !double.IsFinite(c) || !double.IsFinite(d)
            || a == 0 || b == 0 || c == 0 || d == 0)
        {
            return (a * b) - (c * d);
        }

        var ae = Math.ILogB(a);
        var be = Math.ILogB(b);
        var ce = Math.ILogB(c);
        var de = Math.ILogB(d);
        var exponent = Math.Max(ae + be, ce + de);
        a = Math.ScaleB(Math.ScaleB(a, -ae), ae + be - exponent);
        b = Math.ScaleB(b, -be);
        c = Math.ScaleB(Math.ScaleB(c, -ce), ce + de - exponent);
        d = Math.ScaleB(d, -de);
        var product = c * d;
        var correction = Math.FusedMultiplyAdd(-c, d, product);
        var difference = Math.FusedMultiplyAdd(a, b, -product);
        return Math.ScaleB(difference + correction, exponent);
    }
}
