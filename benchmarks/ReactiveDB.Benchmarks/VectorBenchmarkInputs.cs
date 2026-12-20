// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Benchmarks;

/// <summary>Deterministic batch inputs shared by the vector execution benchmarks.</summary>
internal static class VectorBenchmarkInputs
{
    /// <summary>Unselected flat values without nulls.</summary>
    internal const string Flat = "flat";

    /// <summary>Unselected flat values with roughly one null in eight rows.</summary>
    internal const string Masked = "masked";

    /// <summary>Dictionary-encoded values with sixteen entries and nulls.</summary>
    internal const string Dictionary = "dictionary";

    /// <summary>Masked flat values under a selection that repeats every row.</summary>
    internal const string Selection = "selection";

    /// <summary>One repeated value.</summary>
    internal const string Constant = "constant";

    /// <summary>Prime stride scattering values across the distinct range.</summary>
    private const long Stride = 7919;

    /// <summary>Divisor producing quarter-step doubles.</summary>
    private const double Quarter = 4;

    /// <summary>Bits per validity word.</summary>
    private const int Bits = 64;

    /// <summary>Distinct values and dictionary entries.</summary>
    private const int Distinct = 16;

    /// <summary>Validity pattern clearing one bit in eight.</summary>
    private const ulong Pattern = 0x7F7F_7F7F_7F7F_7F7F;

    /// <summary>Times the selection repeats each row.</summary>
    private const int Repeats = 2;

    /// <summary>Creates an integer batch of the requested shape.</summary>
    /// <param name="shape">Shape name.</param>
    /// <param name="rows">Physical rows.</param>
    /// <returns>Batch.</returns>
    internal static VectorBatch<long> Integers(string shape, int rows)
    {
        var values = new long[rows];
        var codes = new int[rows];
        for (var row = 0; row < rows; row++)
        {
            values[row] = (row * Stride) % Distinct;
            codes[row] = row % Distinct;
        }

        var entries = new long[Distinct];
        for (var entry = 0; entry < entries.Length; entry++)
        {
            entries[entry] = entry;
        }

        return Shape(shape, rows, values, entries, codes);
    }

    /// <summary>Creates a double batch of the requested shape.</summary>
    /// <param name="shape">Shape name.</param>
    /// <param name="rows">Physical rows.</param>
    /// <returns>Batch.</returns>
    internal static VectorBatch<double> Doubles(string shape, int rows)
    {
        var values = new double[rows];
        var codes = new int[rows];
        for (var row = 0; row < rows; row++)
        {
            values[row] = ((row * Stride) % Distinct) / Quarter;
            codes[row] = row % Distinct;
        }

        var entries = new double[Distinct];
        for (var entry = 0; entry < entries.Length; entry++)
        {
            entries[entry] = entry / Quarter;
        }

        return Shape(shape, rows, values, entries, codes);
    }

    /// <summary>Wraps generated values in the requested encoding.</summary>
    /// <typeparam name="T">Element type.</typeparam>
    /// <param name="shape">Shape name.</param>
    /// <param name="rows">Physical rows.</param>
    /// <param name="values">Flat values.</param>
    /// <param name="entries">Dictionary entries.</param>
    /// <param name="codes">Dictionary codes.</param>
    /// <returns>Batch.</returns>
    private static VectorBatch<T> Shape<T>(string shape, int rows, T[] values, T[] entries, int[] codes)
        where T : unmanaged, System.Numerics.INumber<T>
    {
        var mask = new ulong[(rows + Bits - 1) / Bits];
        Array.Fill(mask, Pattern);
        var selection = new int[rows * Repeats];
        for (var lane = 0; lane < selection.Length; lane++)
        {
            selection[lane] = lane / Repeats;
        }

        return shape switch
        {
            Flat => new(VectorColumns.Flat<T>(values, null), null),
            Masked => new(VectorColumns.Flat<T>(values, mask), null),
            Dictionary => new(VectorColumns.Dictionary<T>(entries, codes, mask), null),
            Selection => new(VectorColumns.Flat<T>(values, mask), selection),
            _ => new(VectorColumns.Constant(values[0], false, rows), null),
        };
    }
}
