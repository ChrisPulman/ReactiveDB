// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using ReactiveDB;

namespace ReactiveDB.UnicodeTools;

/// <summary>Independently checks the official normalization corpus invariants.</summary>
internal static class Verify
{
    /// <summary>Number of normalization corpus columns.</summary>
    private const int ColumnCount = 5;

    /// <summary>Canonical columns before compatibility mappings.</summary>
    private const int CanonicalColumns = 3;

    /// <summary>Hexadecimal scalar radix.</summary>
    private const int HexRadix = 16;

    /// <summary>Runs the standalone Unicode data tool.</summary>
    /// <param name="args">Tool arguments.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static void Main(string[] args) => Run(args);

    /// <summary>Verifies NFC and NFD for every official corpus row.</summary>
    /// <param name="arguments">Official NormalizationTest.txt path.</param>
    /// <exception cref="InvalidOperationException">A normalization invariant fails.</exception>
    internal static void Run(string[] arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        var count = 0;
        foreach (var line in File.ReadLines(arguments[0]))
        {
            var raw = line.Split('#')[0].Trim();
            if (raw.Length == 0 || raw[0] == '@')
            {
                continue;
            }

            var columns = raw.Split(';');
            var forms = new string[ColumnCount];
            for (var index = 0; index < forms.Length; index++)
            {
                forms[index] = Decode(columns[index]);
            }

            for (var index = 0; index < forms.Length; index++)
            {
                var nfc = index < CanonicalColumns ? forms[1] : forms[3];
                var nfd = index < CanonicalColumns ? forms[2] : forms[4];
                if (UnicodeCanonical.Compose(forms[index]) != nfc || UnicodeCanonical.Decompose(forms[index]) != nfd)
                {
                    throw new InvalidOperationException($"Corpus failure at row {count}, column {index}.");
                }
            }

            count++;
        }

        Console.WriteLine($"Passed {count} normalization rows / {count * ColumnCount * 2} comparisons");
    }

    /// <summary>Decodes a space separated hexadecimal scalar sequence.</summary>
    /// <param name="value">Corpus column.</param>
    /// <returns>UTF-16 sequence.</returns>
    private static string Decode(string value)
    {
        var builder = new StringBuilder();
        foreach (var scalar in value.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            _ = builder.Append(new Rune(Convert.ToInt32(scalar, HexRadix)));
        }

        return builder.ToString();
    }
}
