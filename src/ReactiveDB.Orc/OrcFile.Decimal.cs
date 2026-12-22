// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Reads exact decimal column values.</summary>
public static partial class OrcFile
{
    /// <summary>Decodes exact decimal values and their scales.</summary>
    /// <param name="streams">The column streams.</param>
    /// <param name="count">The number of values.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The exact decimal values.</returns>
    /// <exception cref="FormatException">The data or scales are malformed.</exception>
    private static object?[] DecimalValues(ColumnStreams streams, int count, CancellationToken token)
    {
        const int dataStream = 1;
        const int secondaryStream = 5;
        var data = streams.Get(dataStream);
        var scales = Integers(streams.Get(secondaryStream), count, true, streams.V2, token);
        var result = new object?[count];
        var offset = 0;
        for (var index = 0; index < count; index++)
        {
            token.ThrowIfCancellationRequested();
            if (scales[index] is < int.MinValue or > int.MaxValue)
            {
                throw new FormatException("Decimal scale exceeds the supported integer range.");
            }

            result[index] = new OrcDecimal(DecimalSignificand(data, ref offset, token), (int)scales[index]);
        }

        if (offset != data.Length)
        {
            throw new FormatException("Trailing decimal data.");
        }

        return result;
    }

    /// <summary>Reads a bounded arbitrary precision zigzag integer.</summary>
    /// <param name="data">The encoded stream.</param>
    /// <param name="offset">The stream position.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The signed significand.</returns>
    /// <exception cref="FormatException">The integer is truncated or exceeds its byte limit.</exception>
    private static BigInteger DecimalSignificand(ReadOnlySpan<byte> data, ref int offset, CancellationToken token)
    {
        const int maximumBytes = 256;
        const int payloadBits = 7;
        const int payloadMask = 127;
        const int continuationMask = 128;
        var value = BigInteger.Zero;
        for (var index = 0; index < maximumBytes; index++)
        {
            token.ThrowIfCancellationRequested();
            if (offset >= data.Length)
            {
                throw new FormatException("Truncated decimal integer.");
            }

            var current = data[offset];
            offset++;
            value |= new BigInteger(current & payloadMask) << (index * payloadBits);
            if ((current & continuationMask) == 0)
            {
                return value.IsEven ? value >> 1 : -((value >> 1) + BigInteger.One);
            }
        }

        throw new FormatException("Decimal integer exceeds its byte limit.");
    }
}
