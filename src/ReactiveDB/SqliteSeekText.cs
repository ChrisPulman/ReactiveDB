// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Compares seek values using SQLite's built-in text collations.</summary>
internal static class SqliteSeekText
{
    /// <summary>Compares text in the database encoding for BINARY, or UTF-8 for NOCASE and RTRIM.</summary>
    /// <param name="left">The left value.</param>
    /// <param name="right">The right value.</param>
    /// <param name="collation">The uppercase built-in collation name.</param>
    /// <param name="encoding">The database text encoding.</param>
    /// <returns>The relative sort order.</returns>
    internal static int Compare(string left, string right, string collation, System.Text.Encoding encoding)
    {
        const int StackLimit = 512;
        var comparerEncoding = collation == "BINARY" ? encoding : System.Text.Encoding.UTF8;
        var leftText = left.AsSpan();
        var rightText = right.AsSpan();
        if (collation == "RTRIM")
        {
            leftText = leftText.TrimEnd(' ');
            rightText = rightText.TrimEnd(' ');
        }

        var leftLength = comparerEncoding.GetByteCount(leftText);
        var rightLength = comparerEncoding.GetByteCount(rightText);
        Span<byte> leftBytes = leftLength <= StackLimit ? stackalloc byte[leftLength] : new byte[leftLength];
        Span<byte> rightBytes = rightLength <= StackLimit ? stackalloc byte[rightLength] : new byte[rightLength];
        _ = comparerEncoding.GetBytes(leftText, leftBytes);
        _ = comparerEncoding.GetBytes(rightText, rightBytes);
        if (collation != "NOCASE")
        {
            return leftBytes.SequenceCompareTo(rightBytes);
        }

        var length = Math.Min(leftLength, rightLength);
        for (var index = 0; index < length; index++)
        {
            var leftByte = FoldAscii(leftBytes[index]);
            var rightByte = FoldAscii(rightBytes[index]);
            if (leftByte != rightByte)
            {
                return leftByte.CompareTo(rightByte);
            }

            // SQLite's strnicmp stops at NUL, then its collation compares byte lengths.
            if (leftByte == 0)
            {
                break;
            }
        }

        return leftLength.CompareTo(rightLength);
    }

    /// <summary>Folds the ASCII uppercase range used by SQLite NOCASE.</summary>
    /// <param name="value">The encoded byte.</param>
    /// <returns>The folded byte.</returns>
    private static byte FoldAscii(byte value) => value is >= (byte)'A' and <= (byte)'Z' ? (byte)(value + ('a' - 'A')) : value;
}
