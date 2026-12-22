// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Formats storage measurements using binary units.</summary>
internal static class SqlStorageBytes
{
    /// <summary>Binary unit suffixes.</summary>
    private static readonly string[] Units = ["bytes", "KiB", "MiB", "GiB", "TiB", "PiB", "EiB"];

    /// <summary>Formats a nonnegative byte count with at most two decimal places.</summary>
    /// <param name="bytes">The byte count.</param>
    /// <returns>The invariant measurement text.</returns>
    internal static string Format(long bytes)
    {
        const int scale = 1024;
        ArgumentOutOfRangeException.ThrowIfNegative(bytes);
        if (bytes < scale)
        {
            return bytes.ToString(CultureInfo.InvariantCulture) + (bytes == 1 ? " byte" : " bytes");
        }

        decimal value = bytes;
        var unit = 0;
        while (value >= scale)
        {
            value /= scale;
            unit++;
        }

        return string.Create(CultureInfo.InvariantCulture, $"{value:0.##} {Units[unit]}");
    }
}
