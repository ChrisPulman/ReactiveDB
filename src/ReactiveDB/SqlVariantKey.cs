// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Text;

namespace ReactiveDB;

/// <summary>Builds a prefix-free structural key using the same domains as variant comparison.</summary>
internal static class SqlVariantKey
{
    /// <summary>Sign bit of a binary64 payload.</summary>
    private const ulong Sign = 1UL << 63;

    /// <summary>Returns a key for a frozen node, including embedded null.</summary>
    /// <param name="value">Frozen payload.</param>
    /// <returns>Binary sort key.</returns>
    internal static Blob Create(object? value)
    {
        var writer = new ArrayBufferWriter<byte>();
        Write(writer, value);
        return new(writer.WrittenSpan.ToArray());
    }

    /// <summary>Frames each node with its ordinal domain and terminates variable length sequences.</summary>
    /// <param name="writer">Key destination.</param>
    /// <param name="value">Frozen payload.</param>
    private static void Write(ArrayBufferWriter<byte> writer, object? value)
    {
        var domain = SqlVariantOrder.Domain(value);
        var header = writer.GetSpan(domain.Length + 1);
        var count = Encoding.ASCII.GetBytes(domain, header);
        header[count] = 0;
        writer.Advance(count + 1);
        if (value is IReadOnlyList<object?> items)
        {
            foreach (var item in items)
            {
                Write(writer, item);
            }

            Marker(writer, 0);
        }
        else if (value is IReadOnlyDictionary<string, object?> fields)
        {
            foreach (var pair in fields)
            {
                Marker(writer, 1);
                SqlVariantBinaryKey.Write(writer, pair.Key);
                Write(writer, pair.Value);
            }

            Marker(writer, 0);
        }
        else if (value is not null)
        {
            Scalar(writer, value, domain);
        }
    }

    /// <summary>Writes a typed scalar payload.</summary>
    /// <param name="writer">Key destination.</param>
    /// <param name="value">Non-null scalar.</param>
    /// <param name="domain">Logical comparison category.</param>
    private static void Scalar(ArrayBufferWriter<byte> writer, object value, string domain)
    {
        if (domain == "NUMBER")
        {
            SqlVariantNumericKey.Write(writer, value);
        }
        else if (domain == "FLOAT")
        {
            Floating(writer, SqlVariantOrder.Widen(value));
        }
        else if (value is ManagedGeometry geometry)
        {
            WriteGeometry(writer, geometry);
        }
        else if (SqlExtendedTemporal.IsCalendar(value) || value is TimeOnly or TimeSpan)
        {
            SqlVariantTimeKey.Write(writer, value);
        }
        else
        {
            SqlVariantBinaryKey.Write(writer, value);
        }
    }

    /// <summary>Mirrors the geometry comparison of kind, dimension, positions and components.</summary>
    /// <param name="writer">Key destination.</param>
    /// <param name="geometry">Immutable shape.</param>
    private static void WriteGeometry(ArrayBufferWriter<byte> writer, ManagedGeometry geometry)
    {
        Marker(writer, (byte)geometry.Kind);
        Marker(writer, (byte)geometry.Dimension);
        foreach (var coordinate in geometry.Coordinates)
        {
            Marker(writer, 1);
            Floating(writer, coordinate.X);
            Floating(writer, coordinate.Y);
            Floating(writer, coordinate.Z);
            Floating(writer, coordinate.M);
        }

        Marker(writer, 0);
        foreach (var child in geometry.Children)
        {
            Marker(writer, 1);
            WriteGeometry(writer, child);
        }

        Marker(writer, 0);
    }

    /// <summary>Sorts NaN before negative infinity and collapses signed zero.</summary>
    /// <param name="writer">Key destination.</param>
    /// <param name="value">Widened value.</param>
    private static void Floating(ArrayBufferWriter<byte> writer, double value)
    {
        var bits = BitConverter.DoubleToUInt64Bits(value == 0 ? 0D : value);
        var magnitude = (bits & Sign) == 0 ? bits ^ Sign : ~bits;
        var ordered = double.IsNaN(value) ? 0UL : magnitude;
        BinaryPrimitives.WriteUInt64BigEndian(writer.GetSpan(sizeof(ulong)), ordered);
        writer.Advance(sizeof(ulong));
    }

    /// <summary>Writes a sequence marker.</summary>
    /// <param name="writer">Key destination.</param>
    /// <param name="value">Marker.</param>
    private static void Marker(ArrayBufferWriter<byte> writer, byte value)
    {
        writer.GetSpan(1)[0] = value;
        writer.Advance(1);
    }
}
