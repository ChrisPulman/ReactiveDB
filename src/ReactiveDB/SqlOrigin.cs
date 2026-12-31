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
    /// <summary>Rarely set metadata, shared in one slot so common origins stay small.</summary>
    private readonly Annotations? _annotations;

    /// <summary>Gets known output nullability by projection position, when available.</summary>
    internal bool?[]? Nullable
    {
        get => _annotations?.Nullable;
        init => _annotations = Annotate(Policies, Hidden, value, Table, RenamedDuplicates);
    }

    /// <summary>Gets the collations that are known now, indexed by projection position.</summary>
    internal SqlCollation?[]? Collations => SqlTextPolicy.Resolve(Policies);

    /// <summary>Gets explicit policies indexed by projection position, inherited by derived queries.</summary>
    internal SqlTextPolicy[]? Policies
    {
        get => _annotations?.Policies;
        init => _annotations = Annotate(value, Hidden, Nullable, Table, RenamedDuplicates);
    }

    /// <summary>Gets virtual fields excluded from wildcard output.</summary>
    internal Dictionary<string, string>? Hidden
    {
        get => _annotations?.Hidden;
        init => _annotations = Annotate(Policies, value, Nullable, Table, RenamedDuplicates);
    }

    /// <summary>Gets the scanned table when it has a spatial, vector or collated index.</summary>
    internal SqlTable? Table
    {
        get => _annotations?.Table;
        init => _annotations = Annotate(Policies, Hidden, Nullable, value, RenamedDuplicates);
    }

    /// <summary>Gets whether some storage keys stand for repeated projection labels.</summary>
    internal bool RenamedDuplicates
    {
        get => _annotations?.RenamedDuplicates == true;
        init => _annotations = Annotate(Policies, Hidden, Nullable, Table, value);
    }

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

    /// <summary>Stores optional metadata only when some is present.</summary>
    /// <param name="policies">Explicit collations by projection position.</param>
    /// <param name="hidden">Virtual fields excluded from wildcard output.</param>
    /// <param name="nullable">Joined output nullability.</param>
    /// <param name="table">Scanned table.</param>
    /// <param name="renamedDuplicates">Whether repeated projection labels were assigned unique storage keys.</param>
    /// <returns>Shared metadata when any annotation is present.</returns>
    private static Annotations? Annotate(SqlTextPolicy[]? policies, Dictionary<string, string>? hidden, bool?[]? nullable, SqlTable? table, bool renamedDuplicates) =>
        policies is null && hidden is null && nullable is null && table is null && !renamedDuplicates ? null : new(policies, hidden, nullable, table, renamedDuplicates);

    /// <summary>Optional origin metadata.</summary>
    /// <param name="Policies">Explicit collations by projection position.</param>
    /// <param name="Hidden">Virtual fields excluded from wildcard output.</param>
    /// <param name="Nullable">Joined output nullability.</param>
    /// <param name="Table">Scanned table.</param>
    /// <param name="RenamedDuplicates">Whether repeated projection labels were assigned unique storage keys.</param>
    private sealed record Annotations(SqlTextPolicy[]? Policies, Dictionary<string, string>? Hidden, bool?[]? Nullable, SqlTable? Table, bool RenamedDuplicates);
}
