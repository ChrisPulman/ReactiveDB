// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Locates the independent matrix files and computes their contents from the formulas in generate.py.</summary>
internal static class ParquetMatrixFixtures
{
    /// <summary>Rows in every matrix file.</summary>
    internal const int Rows = 140;

    /// <summary>Distinct ordinary values in each column.</summary>
    private const int Distinct = 50;

    /// <summary>Rows between two nulls.</summary>
    private const uint NullPeriod = 7;

    /// <summary>First null row.</summary>
    private const uint NullRow = 3;

    /// <summary>Gets the values shared by every encoding of each source column.</summary>
    internal static IReadOnlyDictionary<string, object?[]> Columns { get; } = CreateColumns();

    /// <summary>Gets the list values, with null and empty rows and null elements.</summary>
    internal static object?[] Nested { get; } = CreateNested();

    /// <summary>Opens a fixture as a caller-owned stream.</summary>
    /// <param name="name">File name.</param>
    /// <returns>Readable copy.</returns>
    internal static async Task<MemoryStream> OpenAsync(string name)
    {
        var stream = new MemoryStream();
        await stream.WriteAsync(await File.ReadAllBytesAsync(Path.Combine(MalformedInputHarness.Fixtures("ParquetMatrix"), name)));
        stream.Position = 0;
        return stream;
    }

    /// <summary>Converts a cell to text that keeps the CLR type, the sign of zero and the bits of a NaN.</summary>
    /// <param name="value">Cell value.</param>
    /// <returns>Comparable text.</returns>
    internal static string Render(object? value) => value switch
    {
        null => "null",
        float number => $"float:{BitConverter.SingleToInt32Bits(number):X8}",
        double number => $"double:{BitConverter.DoubleToInt64Bits(number):X16}",
        byte[] bytes => $"bytes:{Convert.ToHexString(bytes)}",
        _ => $"{value.GetType().Name}:{ParquetValueText.Render(value)}",
    };

    /// <summary>Computes the scalar columns.</summary>
    /// <returns>Values by source column.</returns>
    private static Dictionary<string, object?[]> CreateColumns()
    {
        const int boolPeriod = 3;
        const int integerStep = 7919;
        const int integerOffset = 100_000;
        const long longStep = 7_919_000_003;
        const long longOffset = 5;
        const float floatStep = 0.25F;
        const double doubleStep = 0.125;
        const int offset = 3;
        const int longText = 40;

        // The generator writes the positive quiet NaN of IEEE 754, while double.NaN is negative.
        const int floatNan = 0x7FC00000;
        const long doubleNan = 0x7FF8000000000000;
        return new(StringComparer.Ordinal)
        {
            ["bool"] = Fill([true, false, true], static row => row % boolPeriod == 0),
            ["int32"] = Fill([int.MinValue, int.MaxValue, 0], static row => (row % Distinct * integerStep) - integerOffset),
            ["int64"] = Fill([long.MinValue, long.MaxValue, 0L], static row => (row % Distinct * longStep) - longOffset),
            ["float"] = Fill([BitConverter.Int32BitsToSingle(floatNan), -0F, float.PositiveInfinity], static row => (row % Distinct * floatStep) - offset),
            ["double"] = Fill([BitConverter.Int64BitsToDouble(doubleNan), -0D, double.NegativeInfinity], static row => (row % Distinct * doubleStep) - offset),
            ["text"] = Fill([string.Empty, "caf\u00e9", new string('x', longText)], static row => $"item-{row % Distinct}"),
            ["fixed"] = Fill([new byte[4], Convert.FromHexString("FFFFFFFF"), Convert.FromHexString("00010203")], static row => BigEndian(row % Distinct)),
        };
    }

    /// <summary>Places boundary values in the first rows and nulls at a fixed period.</summary>
    /// <param name="boundary">Leading values.</param>
    /// <param name="value">Formula of an ordinary row.</param>
    /// <returns>Column values.</returns>
    private static object?[] Fill(object[] boundary, Func<int, object> value)
    {
        var column = new object?[Rows];
        for (var row = 0U; row < Rows; row++)
        {
            if (row % NullPeriod != NullRow)
            {
                column[row] = row < boundary.Length ? boundary[row] : value((int)row);
            }
        }

        return column;
    }

    /// <summary>Computes the nested column.</summary>
    /// <returns>Lists by row.</returns>
    private static object?[] CreateNested()
    {
        const int period = 11;
        const int missing = 5;
        const int empty = 6;
        var column = new object?[Rows];
        for (var row = 0; row < Rows; row++)
        {
            column[row] = (row % period) switch
            {
                missing => null,
                empty => Array.Empty<object?>(),
                _ => new object?[] { (long)row, null, -(long)row },
            };
        }

        return column;
    }

    /// <summary>Encodes a fixed-width value in network order.</summary>
    /// <param name="value">Integer.</param>
    /// <returns>Four bytes.</returns>
    private static byte[] BigEndian(int value)
    {
        var bytes = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32BigEndian(bytes, value);
        return bytes;
    }
}
