// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB.UnicodeTools;

/// <summary>Regenerates canonical Unicode data from the official UCD.</summary>
internal static class Generate
{
    /// <summary>Hexadecimal radix.</summary>
    private const int HexRadix = 16;

    /// <summary>Scalar pair packing width.</summary>
    private const int ScalarWidth = 21;

    /// <summary>Base64 line width.</summary>
    private const int LineWidth = 100;

    /// <summary>Canonical decomposition field index.</summary>
    private const int DecompositionField = 5;

    /// <summary>Runs the standalone Unicode data tool.</summary>
    /// <param name="args">Tool arguments.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static void Main(string[] args) => Run(args);

    /// <summary>Runs deterministic regeneration.</summary>
    /// <param name="arguments">UCD directory and existing output template.</param>
    internal static void Run(string[] arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        var excluded = Exclusions(arguments[0]);
        List<(long Key, int[] Values)> classes = [];
        List<(long Key, int[] Values)> decompositions = [];
        List<(long Key, int[] Values)> compositions = [];
        foreach (var line in File.ReadLines(Path.Combine(arguments[0], "UnicodeData.txt")))
        {
            var fields = line.Split(';');
            var scalar = Convert.ToInt32(fields[0], HexRadix);
            var combiningClass = int.Parse(fields[3], CultureInfo.InvariantCulture);
            if (combiningClass != 0)
            {
                classes.Add((scalar, [combiningClass]));
            }

            var mapping = fields[DecompositionField];
            if (mapping.Length == 0 || mapping[0] == '<')
            {
                continue;
            }

            var parts = mapping.Split(' ');
            var values = new int[parts.Length];
            for (var index = 0; index < parts.Length; index++)
            {
                values[index] = Convert.ToInt32(parts[index], HexRadix);
            }

            decompositions.Add((scalar, values));
            if (values.Length == 2 && !excluded.Contains(scalar))
            {
                compositions.Add((((long)values[0] << ScalarWidth) | (uint)values[1], [scalar]));
            }
        }

        var template = File.ReadAllText(arguments[1]);
        template = Update(template, "Classes", Pack(classes, false));
        template = Update(template, "Decompositions", Pack(decompositions, false));
        template = Update(template, "Compositions", Pack(compositions, true));
        File.WriteAllText(arguments[1], template);
    }

    /// <summary>Reads the full canonical composition exclusion property.</summary>
    /// <param name="directory">UCD directory.</param>
    /// <returns>Excluded scalar values.</returns>
    private static HashSet<int> Exclusions(string directory)
    {
        HashSet<int> excluded = [];
        foreach (var line in File.ReadLines(Path.Combine(directory, "DerivedNormalizationProps.txt")))
        {
            var parts = line.Split('#')[0].Split(';', StringSplitOptions.TrimEntries);
            if (parts.Length < 2 || parts[1] != "Full_Composition_Exclusion")
            {
                continue;
            }

            var bounds = parts[0].Split("..");
            var first = Convert.ToInt32(bounds[0], HexRadix);
            var last = Convert.ToInt32(bounds[^1], HexRadix);
            for (var scalar = first; scalar <= last; scalar++)
            {
                _ = excluded.Add(scalar);
            }
        }

        return excluded;
    }

    /// <summary>Packs a canonical table using deterministic little-endian integers.</summary>
    /// <param name="entries">Table entries in ascending scalar order.</param>
    /// <param name="wide">Whether keys represent scalar pairs.</param>
    /// <returns>Base64 encoded table.</returns>
    private static string Pack(List<(long Key, int[] Values)> entries, bool wide)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(entries.Count);
        foreach (var (key, values) in entries)
        {
            if (wide)
            {
                writer.Write(key);
            }
            else
            {
                writer.Write((int)key);
            }

            writer.Write(values.Length);
            foreach (var value in values)
            {
                writer.Write(value);
            }
        }

        return Convert.ToBase64String(stream.ToArray());
    }

    /// <summary>Replaces one packed constant in the existing decoder template.</summary>
    /// <param name="template">Existing source.</param>
    /// <param name="name">Canonical table name.</param>
    /// <param name="encoded">Packed data.</param>
    /// <returns>Updated source.</returns>
    private static string Update(string template, string name, string encoded)
    {
        var declaration = $"private const string Packed{name} =";
        var start = template.IndexOf(declaration, StringComparison.Ordinal);
        var end = template.IndexOf(';', start) + 1;
        var result = new StringBuilder();
        _ = result.Append(template.AsSpan(0, start)).Append(declaration).Append('\n');
        for (var offset = 0; offset < encoded.Length; offset += LineWidth)
        {
            _ = result.Append(offset == 0 ? "            " : "\n            + ");
            _ = result.Append('"').Append(encoded.AsSpan(offset, Math.Min(LineWidth, encoded.Length - offset))).Append('"');
        }

        _ = result.Append(';').Append(template.AsSpan(end));
        return result.ToString();
    }
}
