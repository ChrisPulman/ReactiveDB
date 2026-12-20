// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Provides operations on immutable packed bit strings.</summary>
public sealed partial class BitString
{
    /// <summary>Inverts each logical bit while preserving the length.</summary>
    /// <returns>A new bit string with inverted bits and zero padding.</returns>
    internal BitString Invert()
    {
        var bytes = new byte[_bytes.Length];
        for (var index = 0; index < bytes.Length; index++)
        {
            bytes[index] = (byte)(_bytes[index] ^ byte.MaxValue);
        }

        return WithClearedPadding(bytes);
    }

    /// <summary>Clears unused low bits before transferring ownership to an immutable result.</summary>
    /// <param name="bytes">Newly computed bytes.</param>
    /// <returns>Result with the original logical width.</returns>
    private BitString WithClearedPadding(byte[] bytes)
    {
        var remainder = Length % BitsPerByte;
        if (remainder != 0)
        {
            var padding = BitsPerByte - remainder;
            bytes[^1] &= (byte)((byte.MaxValue >> padding) << padding);
        }

        return new(bytes, Length);
    }
}
