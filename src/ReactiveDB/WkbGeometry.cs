// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>Reads bounded ISO simple feature binary geometries.</summary>
internal static class WkbGeometry
{
    /// <summary>ISO dimensional type offset.</summary>
    private const int DimensionOffset = 1000;

    /// <summary>Minimum closed ring size.</summary>
    private const int MinimumRingCoordinates = 4;

    /// <summary>Byte limit error.</summary>
    private const string ByteLimitError = "Geometry exceeds the byte limit.";

    /// <summary>Maximum nesting depth.</summary>
    private const int MaximumDepth = 64;

    /// <summary>Maximum input bytes.</summary>
    private const int MaximumBytes = 16 * 1024 * 1024;

    /// <summary>Parses a complete binary geometry.</summary>
    /// <param name="bytes">The bytes.</param>
    /// <param name="cancellationToken">The cancellationToken.</param>
    /// <returns>The result.</returns>
    /// <exception cref="FormatException">The geometry is invalid.</exception>
    /// <exception cref="ArgumentNullException">The input is null.</exception>
    internal static ManagedGeometry Parse(byte[] bytes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        return ParseSpan(bytes, cancellationToken);
    }

    /// <summary>Parses borrowed input without copying or retaining its storage.</summary>
    /// <param name="bytes">Complete binary geometry.</param>
    /// <param name="cancellationToken">Cancels geometry traversal.</param>
    /// <returns>An immutable geometry snapshot.</returns>
    /// <exception cref="FormatException">Malformed or oversized input.</exception>
    internal static ManagedGeometry ParseSpan(ReadOnlySpan<byte> bytes, CancellationToken cancellationToken)
    {
        if (bytes.Length > MaximumBytes)
        {
            throw new FormatException(ByteLimitError);
        }

        var offset = 0;
        var result = Read(bytes, ref offset, 0, cancellationToken);
        if (offset != bytes.Length)
        {
            throw new FormatException("Trailing geometry bytes.");
        }

        return result;
    }

    /// <summary>Writes a standard binary geometry in the requested byte order.</summary>
    /// <param name="geometry">The geometry.</param>
    /// <param name="littleEndian">The littleEndian.</param>
    /// <param name="cancellationToken">The cancellationToken.</param>
    /// <returns>The result.</returns>
    /// <exception cref="FormatException">The geometry is invalid.</exception>
    /// <exception cref="ArgumentNullException">The geometry is null.</exception>
    internal static byte[] Write(ManagedGeometry geometry, bool littleEndian, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        using var stream = new MemoryStream();
        WriteGeometry(stream, geometry, littleEndian, 0, cancellationToken);
        return stream.ToArray();
    }

    /// <summary>Writes one bounded geometry.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="geometry">The geometry.</param>
    /// <param name="little">The little.</param>
    /// <param name="depth">The depth.</param>
    /// <param name="token">The token.</param>
    /// <exception cref="FormatException">The geometry is invalid.</exception>
    private static void WriteGeometry(MemoryStream stream, ManagedGeometry geometry, bool little, int depth, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (depth > MaximumDepth || geometry.Kind < GeometryKind.Point
            || geometry.Kind > GeometryKind.GeometryCollection || geometry.Dimension < GeometryDimension.XY || geometry.Dimension > GeometryDimension.XYZM)
        {
            throw new FormatException("Invalid geometry kind, dimension or nesting.");
        }

        stream.WriteByte(little ? (byte)1 : (byte)0);
        WriteInteger(stream, (uint)((int)geometry.Kind + 1 + ((int)geometry.Dimension * DimensionOffset)), little);
        if (geometry.Kind is GeometryKind.Point or GeometryKind.LineString)
        {
            WritePath(stream, geometry, little, token);
        }
        else
        {
            WriteCollection(stream, geometry, little, depth, token);
        }
    }

    /// <summary>Processes geometry data.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="geometry">The geometry.</param>
    /// <param name="little">The little.</param>
    /// <param name="token">The token.</param>
    /// <exception cref="FormatException">The geometry is invalid.</exception>
    private static void WritePath(MemoryStream stream, ManagedGeometry geometry, bool little, CancellationToken token)
    {
        if (!geometry.Children.IsEmpty || (geometry.Kind == GeometryKind.Point && geometry.Coordinates.Length > 1))
        {
            throw new FormatException("Invalid coordinate geometry.");
        }

        if (geometry.Kind == GeometryKind.LineString)
        {
            if (geometry.Coordinates.Length == 1)
            {
                throw new FormatException("A path requires two coordinates.");
            }

            WriteInteger(stream, (uint)geometry.Coordinates.Length, little);
        }

        if (geometry.Kind == GeometryKind.Point && geometry.IsEmpty)
        {
            WriteCoordinate(stream, new(double.NaN, double.NaN, double.NaN, double.NaN), geometry.Dimension, little);
        }

        foreach (var coordinate in geometry.Coordinates)
        {
            token.ThrowIfCancellationRequested();
            ValidateCoordinate(coordinate);
            WriteCoordinate(stream, coordinate, geometry.Dimension, little);
        }
    }

    /// <summary>Processes geometry data.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="geometry">The geometry.</param>
    /// <param name="little">The little.</param>
    /// <param name="depth">The depth.</param>
    /// <param name="token">The token.</param>
    /// <exception cref="FormatException">The geometry is invalid.</exception>
    private static void WriteCollection(MemoryStream stream, ManagedGeometry geometry, bool little, int depth, CancellationToken token)
    {
        if (!geometry.Coordinates.IsEmpty)
        {
            throw new FormatException("Unexpected collection coordinates.");
        }

        WriteInteger(stream, (uint)geometry.Children.Length, little);
        foreach (var child in geometry.Children)
        {
            ArgumentNullException.ThrowIfNull(child);
            token.ThrowIfCancellationRequested();
            if (geometry.Kind == GeometryKind.Polygon)
            {
                WriteRing(stream, child, geometry.Dimension, little, token);
            }
            else
            {
                ValidateChild(geometry.Kind, geometry.Dimension, child);
                WriteGeometry(stream, child, little, depth + 1, token);
            }
        }
    }

    /// <summary>Validates and encodes a polygon ring without a child header.</summary>
    /// <param name="stream">Binary destination.</param>
    /// <param name="child">Ring coordinates.</param>
    /// <param name="dimension">Enclosing polygon layout.</param>
    /// <param name="little">Whether to use little-endian encoding.</param>
    /// <param name="token">Cancellation before each coordinate.</param>
    /// <exception cref="FormatException">The polygon ring is invalid.</exception>
    private static void WriteRing(MemoryStream stream, ManagedGeometry child, GeometryDimension dimension, bool little, CancellationToken token)
    {
        if (child.Kind != GeometryKind.LineString || child.Dimension != dimension || !child.Children.IsEmpty)
        {
            throw new FormatException("Invalid polygon ring model.");
        }

        if (child.Coordinates.Length < MinimumRingCoordinates || child.Coordinates[0] != child.Coordinates[^1])
        {
            throw new FormatException("Invalid polygon ring.");
        }

        WriteInteger(stream, (uint)child.Coordinates.Length, little);
        foreach (var coordinate in child.Coordinates)
        {
            token.ThrowIfCancellationRequested();
            ValidateCoordinate(coordinate);
            WriteCoordinate(stream, coordinate, dimension, little);
        }
    }

    /// <summary>Writes a count or type.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="value">The value.</param>
    /// <param name="little">The little.</param>
    /// <exception cref="FormatException">The geometry is invalid.</exception>
    private static void WriteInteger(MemoryStream stream, uint value, bool little)
    {
        if (stream.Length > MaximumBytes - sizeof(uint))
        {
            throw new FormatException(ByteLimitError);
        }

        Span<byte> bytes = stackalloc byte[sizeof(uint)];
        if (little)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        }
        else
        {
            BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        }

        stream.Write(bytes);
    }

    /// <summary>Writes the selected ordinates.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="coordinate">The coordinate.</param>
    /// <param name="dimension">The dimension.</param>
    /// <param name="little">The little.</param>
    /// <exception cref="FormatException">The geometry is invalid.</exception>
    private static void WriteCoordinate(MemoryStream stream, in GeometryCoordinate coordinate, GeometryDimension dimension, bool little)
    {
        WriteNumber(stream, coordinate.X, little);
        WriteNumber(stream, coordinate.Y, little);
        if (dimension is GeometryDimension.XYZ or GeometryDimension.XYZM)
        {
            WriteNumber(stream, coordinate.Z, little);
        }

        if (dimension is GeometryDimension.XYM or GeometryDimension.XYZM)
        {
            WriteNumber(stream, coordinate.M, little);
        }
    }

    /// <summary>Writes an ordinate with a bounded output size.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="value">The value.</param>
    /// <param name="little">The little.</param>
    /// <exception cref="FormatException">The geometry is invalid.</exception>
    private static void WriteNumber(MemoryStream stream, double value, bool little)
    {
        if (stream.Length > MaximumBytes - sizeof(double))
        {
            throw new FormatException(ByteLimitError);
        }

        Span<byte> bytes = stackalloc byte[sizeof(double)];
        if (little)
        {
            BinaryPrimitives.WriteDoubleLittleEndian(bytes, value);
        }
        else
        {
            BinaryPrimitives.WriteDoubleBigEndian(bytes, value);
        }

        stream.Write(bytes);
    }

    /// <summary>Reads a tagged geometry.</summary>
    /// <param name="data">The data.</param>
    /// <param name="offset">The offset.</param>
    /// <param name="depth">The depth.</param>
    /// <param name="token">The token.</param>
    /// <returns>The result.</returns>
    /// <exception cref="FormatException">The geometry is invalid.</exception>
    private static ManagedGeometry Read(ReadOnlySpan<byte> data, ref int offset, int depth, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (depth > MaximumDepth || offset >= data.Length || data[offset] > 1)
        {
            throw new FormatException("Invalid geometry header or nesting.");
        }

        var little = data[offset] == 1;
        offset++;
        var type = Integer(data, ref offset, little);
        var dimension = (GeometryDimension)(type / DimensionOffset);
        var kind = (GeometryKind)((type % DimensionOffset) - 1);
        ValidateType(kind, dimension);

        if (kind is GeometryKind.Point or GeometryKind.LineString)
        {
            return ReadPath(data, ref offset, kind, dimension, little, token);
        }

        var childCount = Count(data, ref offset, little);
        var children = ImmutableArray.CreateBuilder<ManagedGeometry>();
        for (var index = 0; index < childCount; index++)
        {
            ManagedGeometry child;
            if (kind == GeometryKind.Polygon)
            {
                child = ReadRing(data, ref offset, dimension, little, token);
            }
            else
            {
                child = Read(data, ref offset, depth + 1, token);
                ValidateChild(kind, dimension, child);
            }

            children.Add(child);
        }

        return new(kind, dimension, [], children.ToImmutable());
    }

    /// <summary>Processes geometry data.</summary>
    /// <param name="data">The data.</param>
    /// <param name="offset">The offset.</param>
    /// <param name="dimension">The dimension.</param>
    /// <param name="little">The little.</param>
    /// <param name="token">The token.</param>
    /// <returns>The result.</returns>
    /// <exception cref="FormatException">The geometry is invalid.</exception>
    private static ManagedGeometry ReadRing(ReadOnlySpan<byte> data, ref int offset, GeometryDimension dimension, bool little, CancellationToken token)
    {
                var count = Count(data, ref offset, little);
                var coordinates = ImmutableArray.CreateBuilder<GeometryCoordinate>();
                for (var coordinate = 0; coordinate < count; coordinate++)
                {
                    token.ThrowIfCancellationRequested();
                    var coordinateValue = ReadCoordinate(data, ref offset, dimension, little);
                    ValidateCoordinate(coordinateValue);

                    coordinates.Add(coordinateValue);
                }

                if (count < MinimumRingCoordinates || coordinates[0] != coordinates[^1])
                {
                    throw new FormatException("Invalid polygon ring.");
                }

                return new(GeometryKind.LineString, dimension, coordinates.ToImmutable(), []);
    }

    /// <summary>Processes geometry data.</summary>
    /// <param name="data">The data.</param>
    /// <param name="offset">The offset.</param>
    /// <param name="kind">The kind.</param>
    /// <param name="dimension">The dimension.</param>
    /// <param name="little">The little.</param>
    /// <param name="token">The token.</param>
    /// <returns>The result.</returns>
    /// <exception cref="FormatException">The geometry is invalid.</exception>
    private static ManagedGeometry ReadPath(ReadOnlySpan<byte> data, ref int offset, GeometryKind kind, GeometryDimension dimension, bool little, CancellationToken token)
    {
            var count = kind == GeometryKind.Point ? 1 : Count(data, ref offset, little);
            var coordinates = ImmutableArray.CreateBuilder<GeometryCoordinate>();
            for (var index = 0; index < count; index++)
            {
                token.ThrowIfCancellationRequested();
                var coordinateValue = ReadCoordinate(data, ref offset, dimension, little);
                if (kind == GeometryKind.Point && EmptyCoordinate(coordinateValue, dimension))
                {
                    return new(kind, dimension, [], []);
                }

                ValidateCoordinate(coordinateValue);

                coordinates.Add(coordinateValue);
            }

            if (kind == GeometryKind.LineString && count == 1)
            {
                throw new FormatException("A path requires two coordinates.");
            }

            return new(kind, dimension, coordinates.ToImmutable(), []);
    }

    /// <summary>Processes geometry data.</summary>
    /// <param name="data">The data.</param>
    /// <param name="offset">The offset.</param>
    /// <param name="dimension">The dimension.</param>
    /// <param name="little">The little.</param>
    /// <returns>The result.</returns>
    /// <exception cref="FormatException">The geometry is invalid.</exception>
    private static GeometryCoordinate ReadCoordinate(ReadOnlySpan<byte> data, ref int offset, GeometryDimension dimension, bool little)
    {
        var x = Number(data, ref offset, little);
        var y = Number(data, ref offset, little);
        var z = dimension is GeometryDimension.XYZ or GeometryDimension.XYZM ? Number(data, ref offset, little) : 0;
        var m = dimension is GeometryDimension.XYM or GeometryDimension.XYZM ? Number(data, ref offset, little) : 0;
        return new(x, y, z, m);
    }

    /// <summary>Processes geometry data.</summary>
    /// <param name="coordinate">The coordinate.</param>
    /// <param name="dimension">The dimension.</param>
    /// <returns>The result.</returns>
    /// <exception cref="FormatException">The geometry is invalid.</exception>
    private static bool EmptyCoordinate(in GeometryCoordinate coordinate, GeometryDimension dimension) =>
        double.IsNaN(coordinate.X) && double.IsNaN(coordinate.Y)
        && (dimension is not (GeometryDimension.XYZ or GeometryDimension.XYZM) || double.IsNaN(coordinate.Z))
        && (dimension is not (GeometryDimension.XYM or GeometryDimension.XYZM) || double.IsNaN(coordinate.M));

    /// <summary>Processes geometry data.</summary>
    /// <param name="coordinate">The coordinate.</param>
    /// <exception cref="FormatException">The geometry is invalid.</exception>
    private static void ValidateCoordinate(in GeometryCoordinate coordinate)
    {
        if (!double.IsFinite(coordinate.X) || !double.IsFinite(coordinate.Y) || !double.IsFinite(coordinate.Z) || !double.IsFinite(coordinate.M))
        {
            throw new FormatException("Nonfinite coordinate.");
        }
    }

    /// <summary>Validates a collection member.</summary>
    /// <param name="kind">The parent kind.</param>
    /// <param name="dimension">The parent dimension.</param>
    /// <param name="child">The member.</param>
    /// <exception cref="FormatException">The member is incompatible.</exception>
    private static void ValidateChild(GeometryKind kind, GeometryDimension dimension, ManagedGeometry child)
    {
                var expected = kind switch
                {
                    GeometryKind.MultiPoint => GeometryKind.Point,
                    GeometryKind.MultiLineString => GeometryKind.LineString,
                    GeometryKind.MultiPolygon => GeometryKind.Polygon,
                    _ => child.Kind,
                };
                if (child.Kind != expected || child.Dimension != dimension)
                {
                    throw new FormatException("Invalid component type or dimension.");
        }
    }

    /// <summary>Validates a decoded type.</summary>
    /// <param name="kind">The shape kind.</param>
    /// <param name="dimension">The layout.</param>
    /// <exception cref="FormatException">The type is unsupported.</exception>
    private static void ValidateType(GeometryKind kind, GeometryDimension dimension)
    {
        if (dimension > GeometryDimension.XYZM || kind < GeometryKind.Point || kind > GeometryKind.GeometryCollection)
        {
            throw new FormatException("Unsupported geometry type.");
        }
    }

    /// <summary>Reads a bounded count.</summary>
    /// <param name="data">The data.</param>
    /// <param name="offset">The offset.</param>
    /// <param name="little">The little.</param>
    /// <returns>The result.</returns>
    /// <exception cref="FormatException">The geometry is invalid.</exception>
    private static int Count(ReadOnlySpan<byte> data, ref int offset, bool little)
    {
        var value = Integer(data, ref offset, little);
        if (value > (data.Length - offset) / sizeof(uint))
        {
            throw new FormatException("Invalid component count.");
        }

        return (int)value;
    }

    /// <summary>Reads an unsigned integer.</summary>
    /// <param name="data">The data.</param>
    /// <param name="offset">The offset.</param>
    /// <param name="little">The little.</param>
    /// <returns>The result.</returns>
    /// <exception cref="FormatException">The geometry is invalid.</exception>
    private static uint Integer(ReadOnlySpan<byte> data, ref int offset, bool little)
    {
        if (data.Length - offset < sizeof(uint))
        {
            throw new FormatException("Truncated geometry.");
        }

        var span = data.Slice(offset, sizeof(uint));
        offset += sizeof(uint);
        return little ? BinaryPrimitives.ReadUInt32LittleEndian(span) : BinaryPrimitives.ReadUInt32BigEndian(span);
    }

    /// <summary>Reads an ordinate.</summary>
    /// <param name="data">The data.</param>
    /// <param name="offset">The offset.</param>
    /// <param name="little">The little.</param>
    /// <returns>The result.</returns>
    /// <exception cref="FormatException">The geometry is invalid.</exception>
    private static double Number(ReadOnlySpan<byte> data, ref int offset, bool little)
    {
        if (data.Length - offset < sizeof(double))
        {
            throw new FormatException("Truncated ordinate.");
        }

        var span = data.Slice(offset, sizeof(double));
        offset += sizeof(double);
        return little ? BinaryPrimitives.ReadDoubleLittleEndian(span) : BinaryPrimitives.ReadDoubleBigEndian(span);
    }
}
