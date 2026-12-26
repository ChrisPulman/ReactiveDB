// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Knows which ReactiveDB types an exported Parquet file can store.</summary>
internal static class ParquetTypes
{
    /// <summary>Names of the types without a Parquet form. A list, structure or map of them has none either.</summary>
    private static readonly FrozenSet<string> Unknown = new[]
    {
        "HUGEINT", "UHUGEINT", "BIGNUM", "INTERVAL", "TIMETZ", "BIT", "VARIANT", "GEOMETRY", "TUPLE", "UNION",
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Reports whether a file can store the values of a type.</summary>
    /// <param name="type">Declared type.</param>
    /// <returns>Whether the type has a Parquet form.</returns>
    internal static bool Stores(string type)
    {
        // Open groups. A structure has names before its types, which can be words such as "interval".
        var structures = new Stack<bool>();
        var (previous, isName) = (string.Empty, false);
        var tokens = new SqlTokens(type);
        while (tokens.MoveNext())
        {
            if (tokens.Is("("))
            {
                structures.Push(previous.Equals("STRUCT", StringComparison.OrdinalIgnoreCase));
                isName = structures.Peek();
            }
            else if (tokens.Is(")"))
            {
                _ = structures.TryPop(out _);
            }
            else if (tokens.Is(","))
            {
                isName = structures.TryPeek(out var structure) && structure;
            }
            else if (isName)
            {
                isName = false;
                previous = string.Empty;
                continue;
            }
            else if (Unknown.Contains(tokens.Name) || (tokens.Name.Equals("WITH", StringComparison.OrdinalIgnoreCase) && previous.Equals("TIME", StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }

            previous = tokens.Name;
        }

        return true;
    }
}
