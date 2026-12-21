// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Arrow IPC fixed-size binary writing.</summary>
public static partial class ArrowIpc
{
    /// <summary>Writes contiguous fixed-size binary slots, leaving null slots zeroed.</summary>
    /// <param name="values">Column values.</param>
    /// <param name="body">Message body.</param>
    /// <param name="buffers">Buffer offset and length words.</param>
    /// <param name="width">Number of bytes in each slot, including zero.</param>
    /// <exception cref="ArgumentException">A non-null value has an incorrect width.</exception>
    private static void WriteFixedBinary(ReadOnlySpan<object?> values, MemoryStream body, List<long> buffers, int width)
    {
        var data = ReserveBuffer(body, buffers, checked(values.Length * width));
        for (var row = 0; row < values.Length; row++)
        {
            if (values[row] is not byte[] bytes)
            {
                continue;
            }

            if (bytes.Length != width)
            {
                throw new ArgumentException("Binary value does not match its fixed width.", nameof(values));
            }

            bytes.AsSpan().CopyTo(data.Slice(row * width, width));
        }
    }
}
