// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Expands validated LZ backreferences, including overlapping runs.</summary>
internal static class RawMatch
{
    /// <summary>Copies an existing pattern and doubles the available prefix after each copy.</summary>
    /// <param name="output">Decoded block.</param>
    /// <param name="written">Start of the destination.</param>
    /// <param name="distance">Distance to the first byte of the pattern.</param>
    /// <param name="length">Length of the decoded match.</param>
    internal static void Copy(Span<byte> output, int written, int distance, int length)
    {
        var source = written - distance;
        if (distance == 1)
        {
            output.Slice(written, length).Fill(output[source]);
            return;
        }

        while (length > 0)
        {
            var count = Math.Min(length, written - source);
            output.Slice(source, count).CopyTo(output[written..]);
            written += count;
            length -= count;
        }
    }
}
