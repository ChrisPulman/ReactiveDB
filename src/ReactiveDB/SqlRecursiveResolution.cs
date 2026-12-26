// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Bounds recursive schema resolution and compares fixed-point metadata.</summary>
internal static class SqlRecursiveResolution
{
    /// <summary>Maximum number of step bindings during schema resolution.</summary>
    private const int MaximumBindings = 64;

    /// <summary>Retains arithmetic projection types when rebinding dependent recursive members.</summary>
    /// <typeparam name="T">Working row type.</typeparam>
    /// <param name="source">Input to this projection.</param>
    /// <param name="names">Projected columns.</param>
    /// <param name="mapping">Bound expressions.</param>
    internal static void BindArithmetic<T>(IAsyncEnumerable<T> source, string[] names, Dictionary<string, Func<T, object?>> mapping)
    {
        if (source is not SqlRecursiveRows { Mutual: true })
        {
            return;
        }

        foreach (var name in names)
        {
            var reader = mapping[name];
            if (reader.Target is not SqlBinaryReader<T> binary)
            {
                continue;
            }

            var typed = SqlGetTypeMetadata.Binary(binary.Left, binary.Right, binary.Operation, reader, inspection: true);
            binary.ResultType = SqlTypeInspection.Declaration(typed);
        }
    }

    /// <summary>Rejects a schema that has not stabilized within the binding limit.</summary>
    /// <param name="attempt">Zero-based binding attempt.</param>
    /// <exception cref="FormatException">Resolution exceeded its limit.</exception>
    internal static void CheckAttempt(int attempt)
    {
        if (attempt >= MaximumBindings)
        {
            throw new FormatException("Recursive type resolution did not converge.");
        }
    }

    /// <summary>Checks whether declarations and collation policies have stabilized.</summary>
    /// <param name="left">Previously resolved metadata.</param>
    /// <param name="right">Newly resolved metadata.</param>
    /// <param name="width">Output column count.</param>
    /// <returns>Whether the recursive binding has reached a fixed point.</returns>
    internal static bool Same(SqlOrigin left, SqlOrigin right, int width)
    {
        for (var index = 0; index < width; index++)
        {
            if (!SameType(left, right, index) || !SameCollation(left, right, index))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Compares one positional declaration.</summary>
    /// <param name="left">Previous metadata.</param>
    /// <param name="right">Next metadata.</param>
    /// <param name="index">Column ordinal.</param>
    /// <returns>Whether declarations agree.</returns>
    private static bool SameType(SqlOrigin left, SqlOrigin right, int index) => left.CastTypes![index] == right.CastTypes![index];

    /// <summary>Compares one positional collation identity.</summary>
    /// <param name="left">Previous metadata.</param>
    /// <param name="right">Next metadata.</param>
    /// <param name="index">Column ordinal.</param>
    /// <returns>Whether collations agree.</returns>
    private static bool SameCollation(SqlOrigin left, SqlOrigin right, int index) => left.Collations?[index]?.Name == right.Collations?[index]?.Name;
}
