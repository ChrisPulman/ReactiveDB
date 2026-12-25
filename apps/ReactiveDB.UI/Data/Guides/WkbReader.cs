// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;

namespace ReactiveDB.UI.Data.Guides;

/// <summary>Reads shapes in the binary form that databases and data files exchange. MySQL and MariaDB put the number of the coordinate system in front of it.</summary>
internal ref struct WkbReader
{
    /// <summary>Deepest accepted nesting of collections.</summary>
    private const int MaximumDepth = 16;

    /// <summary>Bytes of the number of the coordinate system.</summary>
    private const int SystemLength = 4;

    /// <summary>Marks a third value for each point.</summary>
    private const uint HasHeight = 0x80000000;

    /// <summary>Marks a measure for each point.</summary>
    private const uint HasMeasure = 0x40000000;

    /// <summary>Marks a number of the coordinate system.</summary>
    private const uint HasSystem = 0x20000000;

    /// <summary>Difference between kinds of shapes with other numbers of values.</summary>
    private const uint Step = 1000;

    /// <summary>First kind with three values for each point.</summary>
    private const uint Heights = Step;

    /// <summary>First kind with four values for each point.</summary>
    private const uint HeightsAndMeasures = 3 * Step;

    /// <summary>Kind of a line.</summary>
    private const uint Line = 2;

    /// <summary>Kind of an area.</summary>
    private const uint Area = 3;

    /// <summary>Kind of a collection of different shapes. The kinds of several equal shapes are between it and areas.</summary>
    private const uint Collection = 7;

    /// <summary>Bytes of the values that are drawn.</summary>
    private const int PairLength = 2 * sizeof(double);

    /// <summary>Receives the coordinates.</summary>
    private readonly ShapeBuilder _builder;

    /// <summary>Bytes that are not read yet.</summary>
    private ReadOnlySpan<byte> _rest;

    /// <summary>Whether the lowest byte of a number comes first.</summary>
    private bool _isLittle;

    /// <summary>Initializes a new instance of the <see cref="WkbReader"/> struct.</summary>
    /// <param name="bytes">Bytes of the shape.</param>
    /// <param name="builder">Receives the coordinates.</param>
    private WkbReader(ReadOnlySpan<byte> bytes, ShapeBuilder builder)
    {
        _rest = bytes;
        _builder = builder;
    }

    /// <summary>Reads a shape.</summary>
    /// <param name="bytes">Bytes.</param>
    /// <param name="builder">Receives the coordinates. It can hold a part of a shape after a failure.</param>
    /// <returns>Whether all bytes are one shape, which can be empty.</returns>
    internal static bool TryRead(ReadOnlySpan<byte> bytes, ShapeBuilder builder)
    {
        var reader = new WkbReader(bytes, builder);
        if (reader.Shape(0) && reader._rest.IsEmpty)
        {
            return true;
        }

        if (bytes.Length <= SystemLength)
        {
            return false;
        }

        builder.Clear();
        reader = new(bytes[SystemLength..], builder);
        return reader.Shape(0) && reader._rest.IsEmpty;
    }

    /// <summary>Counts the values of each point that are not drawn.</summary>
    /// <param name="kind">Kind with its marks.</param>
    /// <returns>The number of values.</returns>
    private static int More(uint kind) => (kind & ~(HasHeight | HasMeasure | HasSystem)) switch
    {
        >= HeightsAndMeasures => BitOperations.PopCount(HasHeight | HasMeasure),
        >= Heights => 1,
        _ => BitOperations.PopCount(kind & (HasHeight | HasMeasure)),
    };

    /// <summary>Reads one shape with its byte order and kind.</summary>
    /// <param name="depth">Nesting.</param>
    /// <returns>Whether it is valid.</returns>
    private bool Shape(int depth)
    {
        if (_rest.IsEmpty || _rest[0] > 1 || depth > MaximumDepth)
        {
            return false;
        }

        _isLittle = _rest[0] == 1;
        _rest = _rest[1..];
        if (!Number(out var kind) || ((kind & HasSystem) != 0 && !Number(out _)))
        {
            return false;
        }

        var more = More(kind);
        return ((kind & ~(HasHeight | HasMeasure | HasSystem)) % Step) switch
        {
            1 => Point(more),
            Line => Points(ShapeKind.Line, false, more),
            Area => Polygon(more),
            > Area and <= Collection => Shapes(depth),
            _ => false,
        };
    }

    /// <summary>Reads one point.</summary>
    /// <param name="more">Number of values that are not drawn.</param>
    /// <returns>Whether it is valid.</returns>
    private bool Point(int more)
    {
        var isRead = Pair(more);
        _builder.Close(ShapeKind.Point);
        return isRead;
    }

    /// <summary>Reads counted coordinates.</summary>
    /// <param name="kind">How they are drawn.</param>
    /// <param name="isHole">Whether they are a hole.</param>
    /// <param name="more">Number of values of each point that are not drawn.</param>
    /// <returns>Whether they are valid.</returns>
    private bool Points(ShapeKind kind, bool isHole, int more)
    {
        if (!Number(out var count) || count > _rest.Length)
        {
            return false;
        }

        for (var index = 0; index < count; index++)
        {
            if (!Pair(more))
            {
                return false;
            }
        }

        _builder.Close(kind, isHole);
        return true;
    }

    /// <summary>Reads the outer ring and the holes of an area.</summary>
    /// <param name="more">Number of values of each point that are not drawn.</param>
    /// <returns>Whether they are valid.</returns>
    private bool Polygon(int more)
    {
        if (!Number(out var count))
        {
            return false;
        }

        for (var index = 0; index < count; index++)
        {
            if (!Points(ShapeKind.Area, index != 0, more))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Reads several complete shapes.</summary>
    /// <param name="depth">Nesting.</param>
    /// <returns>Whether they are valid.</returns>
    private bool Shapes(int depth)
    {
        if (!Number(out var count))
        {
            return false;
        }

        for (var index = 0; index < count; index++)
        {
            if (!Shape(depth + 1))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Reads the values of one point.</summary>
    /// <param name="more">Number of values that are not drawn.</param>
    /// <returns>Whether there are enough bytes.</returns>
    private bool Pair(int more)
    {
        var length = PairLength + (more * sizeof(double));
        if (_rest.Length < length)
        {
            return false;
        }

        var (x, y) = _isLittle
            ? (BinaryPrimitives.ReadDoubleLittleEndian(_rest), BinaryPrimitives.ReadDoubleLittleEndian(_rest[sizeof(double)..]))
            : (BinaryPrimitives.ReadDoubleBigEndian(_rest), BinaryPrimitives.ReadDoubleBigEndian(_rest[sizeof(double)..]));
        _rest = _rest[length..];
        _builder.Add(x, y);
        return true;
    }

    /// <summary>Reads a whole number.</summary>
    /// <param name="value">Number.</param>
    /// <returns>Whether there are enough bytes.</returns>
    private bool Number(out uint value)
    {
        if (_rest.Length < sizeof(uint))
        {
            value = 0;
            return false;
        }

        value = _isLittle ? BinaryPrimitives.ReadUInt32LittleEndian(_rest) : BinaryPrimitives.ReadUInt32BigEndian(_rest);
        _rest = _rest[sizeof(uint)..];
        return true;
    }
}
