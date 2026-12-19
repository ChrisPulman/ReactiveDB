// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Preserves the original declaration for direct SQL table projections.</summary>
/// <param name="Layout">Declared SQL types and accessors.</param>
/// <param name="Statement">Parsed projection.</param>
/// <param name="CastTypes">Explicit cast declarations indexed by projection position.</param>
/// <param name="Structs">Ordered field readers for struct-valued columns.</param>
internal sealed record SqlOrigin(SqlLayout? Layout, Match Statement, string?[]? CastTypes = null, ISqlStruct?[]? Structs = null)
{
    /// <summary>Gets explicit collations indexed by projection position, inherited by derived queries.</summary>
    internal SqlCollation?[]? Collations { get; init; }

    /// <summary>Gets virtual fields excluded from wildcard output.</summary>
    internal Dictionary<string, string>? Hidden { get; init; }

    /// <summary>Applies the default integer type to untyped null elements.</summary>
    /// <param name="type">Bound declaration.</param>
    /// <returns>Usable catalog type.</returns>
    internal static string Resolve(string type)
    {
        if (type.StartsWith("NULL", StringComparison.Ordinal))
        {
            return string.Concat("INTEGER", type.AsSpan("NULL".Length));
        }

        return SqlSetStruct.IsStruct(type)
            ? type.Replace(" NULL,", " INTEGER,", StringComparison.Ordinal)
                .Replace(" NULL)", " INTEGER)", StringComparison.Ordinal)
                .Replace(" NULL[", " INTEGER[", StringComparison.Ordinal)
            : type;
    }

    /// <summary>Resolves a remaining untyped null only at an external schema boundary.</summary>
    /// <param name="index">Projection ordinal.</param>
    /// <returns>Column declaration when known.</returns>
    internal string? Declaration(int index) => CastTypes?[index] is { } type ? Resolve(type) : null;
}
