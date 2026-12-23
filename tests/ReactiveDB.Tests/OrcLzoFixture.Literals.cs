// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Creates independent LZO-compressed ORC fixtures.</summary>
internal static partial class OrcLzoFixture
{
    /// <summary>Encodes one nonempty literal run without a terminal marker.</summary>
    /// <param name="bytes">Literal bytes.</param>
    /// <returns>The encoded run.</returns>
    /// <exception cref="ArgumentNullException">The bytes are null.</exception>
    /// <exception cref="ArgumentException">The run is empty.</exception>
    internal static byte[] Literals(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        if (bytes.Length == 0)
        {
            throw new ArgumentException("A literal run must not be empty.", nameof(bytes));
        }

        const int maximumInitial = 238;
        const int initialOffset = 17;
        if (bytes.Length <= maximumInitial)
        {
            var result = new byte[bytes.Length + 1];
            result[0] = (byte)(bytes.Length + initialOffset);
            bytes.CopyTo(result, 1);
            return result;
        }

        const int extendedOffset = 18;
        const int extensionUnit = 255;
        var zeros = (bytes.Length - extendedOffset - 1) / extensionUnit;
        const int fixedBytes = 2;
        var headerLength = zeros + fixedBytes;
        var encoded = new byte[checked(bytes.Length + headerLength)];
        encoded[headerLength - 1] = (byte)(bytes.Length - extendedOffset - (zeros * extensionUnit));
        bytes.CopyTo(encoded, headerLength);
        return encoded;
    }
}
