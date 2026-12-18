// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;

namespace ReactiveDB;

/// <summary>Decodes bounded repetition and definition sections without consuming values.</summary>
internal static class ParquetLevels
{
    /// <summary>Maximum number of page entries.</summary>
    private const int MaximumValues = 16_777_216;

    /// <summary>Maximum schema nesting level.</summary>
    private const int MaximumLevel = 64;

    /// <summary>Length prefix size.</summary>
    private const int PrefixBytes = sizeof(uint);

    /// <summary>Decodes V1 length-prefixed level sections.</summary>
    /// <param name="body">The body argument.</param>
    /// <param name="count">The count argument.</param>
    /// <param name="maxRepetition">The maxRepetition argument.</param>
    /// <param name="maxDefinition">The maxDefinition argument.</param>
    /// <returns>The decoded levels and consumed framing where applicable.</returns>
    internal static (uint[] Repetition, uint[] Definition, int Consumed) DecodeV1(byte[] body, int count, int maxRepetition, int maxDefinition)
    {
        Validate(body, count, maxRepetition, maxDefinition);
        var offset = 0;
        var repetition = ReadV1(body, count, maxRepetition, ref offset);
        var definition = ReadV1(body, count, maxDefinition, ref offset);
        return (repetition, definition, offset);
    }

    /// <summary>Decodes V2 externally sized level sections.</summary>
    /// <param name="body">The body argument.</param>
    /// <param name="count">The count argument.</param>
    /// <param name="maxRepetition">The maxRepetition argument.</param>
    /// <param name="maxDefinition">The maxDefinition argument.</param>
    /// <param name="repetitionBytes">The repetitionBytes argument.</param>
    /// <param name="definitionBytes">The definitionBytes argument.</param>
    /// <returns>The decoded levels and consumed framing where applicable.</returns>
    internal static (uint[] Repetition, uint[] Definition, int Consumed) DecodeV2(byte[] body, int count, int maxRepetition, int maxDefinition, int repetitionBytes, int definitionBytes)
    {
        Validate(body, count, maxRepetition, maxDefinition);
        var offset = 0;
        var repetition = Read(body, count, maxRepetition, repetitionBytes, ref offset);
        var definition = Read(body, count, maxDefinition, definitionBytes, ref offset);
        return (repetition, definition, offset);
    }

    /// <summary>Validates dimensions before allocating arrays.</summary>
    /// <param name="body">The body argument.</param>
    /// <param name="count">The count argument.</param>
    /// <param name="maxRepetition">The maxRepetition argument.</param>
    /// <param name="maxDefinition">The maxDefinition argument.</param>
    private static void Validate(byte[] body, int count, int maxRepetition, int maxDefinition)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, MaximumValues);
        ArgumentOutOfRangeException.ThrowIfNegative(maxRepetition);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxRepetition, MaximumLevel);
        ArgumentOutOfRangeException.ThrowIfNegative(maxDefinition);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxDefinition, MaximumLevel);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxRepetition, maxDefinition);
    }

    /// <summary>Reads the optional V1 framing.</summary>
    /// <param name="body">The body argument.</param>
    /// <param name="count">The count argument.</param>
    /// <param name="maximum">The maximum argument.</param>
    /// <param name="offset">The offset argument.</param>
    /// <returns>The decoded levels and consumed framing where applicable.</returns>
    /// <exception cref="InvalidDataException">The section is malformed.</exception>
    private static uint[] ReadV1(byte[] body, int count, int maximum, ref int offset)
    {
        if (maximum == 0)
        {
            return new uint[count];
        }

        if (body.Length - offset < PrefixBytes)
        {
            throw new InvalidDataException("Truncated level length.");
        }

        var length = BinaryPrimitives.ReadUInt32LittleEndian(body.AsSpan(offset));
        offset += PrefixBytes;
        if (length > int.MaxValue)
        {
            throw new InvalidDataException("Invalid level length.");
        }

        return Read(body, count, maximum, (int)length, ref offset);
    }

    /// <summary>Decodes a complete bounded hybrid section and validates schema levels.</summary>
    /// <param name="body">The body argument.</param>
    /// <param name="count">The count argument.</param>
    /// <param name="maximum">The maximum argument.</param>
    /// <param name="length">The length argument.</param>
    /// <param name="offset">The offset argument.</param>
    /// <returns>The decoded levels and consumed framing where applicable.</returns>
    /// <exception cref="InvalidDataException">The section is malformed.</exception>
    private static uint[] Read(byte[] body, int count, int maximum, int length, ref int offset)
    {
        if (length < 0 || length > body.Length - offset)
        {
            throw new InvalidDataException("Invalid level section bounds.");
        }

        if (maximum == 0)
        {
            if (length != 0)
            {
                throw new InvalidDataException("Implicit levels must have no encoded bytes.");
            }

            return new uint[count];
        }

        var width = BitOperations.Log2((uint)maximum) + 1;
        var result = ParquetRle.Decode(body.AsSpan(offset, length).ToArray(), width, count);
        foreach (var value in result)
        {
            if (value > maximum)
            {
                throw new InvalidDataException("Level exceeds schema maximum.");
            }
        }

        offset += length;
        return result;
    }
}
