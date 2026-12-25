// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.UI.Data.Files.Reports;

/// <summary>Names of the numbers in Parquet metadata.</summary>
internal static class ParquetNames
{
    /// <summary>Compression methods by number.</summary>
    private static readonly string[] Codecs = ["None", "Snappy", "Gzip", "LZO", "Brotli", "LZ4", "Zstandard", "LZ4 raw"];

    /// <summary>Value encodings by number.</summary>
    private static readonly string[] Encodings =
    [
        "Plain", string.Empty, "Plain dictionary", "RLE", "Bit packed", "Delta binary packed", "Delta length byte array", "Delta byte array", "RLE dictionary", "Byte stream split",
    ];

    /// <summary>Names a compression method.</summary>
    /// <param name="codec">Number.</param>
    /// <returns>The name, or the number when it is not known.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Codec(long codec) => Name(Codecs, codec);

    /// <summary>Names value encodings.</summary>
    /// <param name="encodings">Numbers.</param>
    /// <returns>Names separated by commas.</returns>
    internal static string Encoding(IReadOnlyList<long> encodings)
    {
        var names = new List<string>(encodings.Count);
        foreach (var encoding in encodings)
        {
            names.Add(Name(Encodings, encoding));
        }

        return string.Join(", ", names);
    }

    /// <summary>Finds a name.</summary>
    /// <param name="names">Known names.</param>
    /// <param name="number">Number.</param>
    /// <returns>The name or the number.</returns>
    private static string Name(string[] names, long number) =>
        number >= 0 && number < names.Length && names[number].Length != 0 ? names[number] : number.ToString(CultureInfo.InvariantCulture);
}
