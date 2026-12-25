// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Gives the parts of a requested table the spelling of the stored parts that mean the same, so that only real differences are left.</summary>
internal static class StructureAlignment
{
    /// <summary>Aligns the columns. New columns follow the stored ones.</summary>
    /// <param name="wanted">Requested table, with its columns in the order of the source.</param>
    /// <param name="forms">Both tables.</param>
    /// <returns>The requested table.</returns>
    internal static TableModel Columns(TableModel wanted, TableForms forms)
    {
        var columns = new List<ColumnModel>(wanted.Columns.Count);
        var added = new List<ColumnModel>();
        for (var index = 0; index < forms.Stored.Columns.Count; index++)
        {
            var position = DesignEdits.IndexOf(wanted.Columns, column => column.Name == forms.Stored.Columns[index].Name);
            if (position >= 0)
            {
                columns.Add(Column(wanted.Columns[position], forms, position, index));
            }
        }

        foreach (var column in wanted.Columns)
        {
            if (forms.Stored.Column(column.Name) is null)
            {
                added.Add(column);
            }
        }

        return wanted with { Columns = [.. columns, .. added] };
    }

    /// <summary>Aligns the checks.</summary>
    /// <param name="wanted">Requested checks.</param>
    /// <param name="stored">Stored checks, each with the spelling of the requested ones or null when it has none.</param>
    /// <param name="keepsOthers">Whether stored checks without counterpart stay, because some checks of the source could not be converted.</param>
    /// <returns>The requested checks.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static IReadOnlyList<CheckModel> Checks(IReadOnlyList<CheckModel> wanted, IReadOnlyList<(CheckModel Part, CheckModel? Spelled)> stored, bool keepsOthers) =>
        Parts(wanted, stored, static (left, right) => StructureText.IsSame(left.Expression, right.Expression), keepsOthers);

    /// <summary>Aligns the indexes by what they do, whatever their names are.</summary>
    /// <param name="wanted">Requested indexes.</param>
    /// <param name="stored">Stored indexes, each with the spelling of the requested ones or null when it has none.</param>
    /// <param name="keepsOthers">Whether stored indexes without counterpart stay, because some indexes of the source could not be converted.</param>
    /// <returns>The requested indexes.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static IReadOnlyList<IndexModel> Indexes(IReadOnlyList<IndexModel> wanted, IReadOnlyList<(IndexModel Part, IndexModel? Spelled)> stored, bool keepsOthers) => Parts(
        wanted,
        stored,
        static (left, right) => left.IsUnique == right.IsUnique && IsSame(left.Parts, right.Parts) && StructureText.IsSame(left.Filter, right.Filter),
        keepsOthers);

    /// <summary>Aligns the references. A source that has no actions says nothing about them.</summary>
    /// <param name="wanted">Requested references.</param>
    /// <param name="stored">Stored references.</param>
    /// <param name="hasActions">Whether the source of the requested table has actions.</param>
    /// <returns>The requested references.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static IReadOnlyList<ForeignKeyModel> References(IReadOnlyList<ForeignKeyModel> wanted, IReadOnlyList<ForeignKeyModel> stored, bool hasActions) => Parts(
        wanted,
        SqlList.Map(stored, static key => (key, (ForeignKeyModel?)key)),
        (left, right) => IsSame(left, right) && (!hasActions || (Action(left.OnDelete) == Action(right.OnDelete) && Action(left.OnUpdate) == Action(right.OnUpdate))),
        false);

    /// <summary>Lets the names of indexes differ that MySQL makes for references. It names them after the reference or its first column.</summary>
    /// <param name="wanted">Requested table.</param>
    /// <param name="stored">Stored table.</param>
    /// <returns>The requested table.</returns>
    internal static TableModel ReferenceIndexes(TableModel wanted, TableModel stored) => wanted with
    {
        Indexes = SqlList.Map(wanted.Indexes, index =>
        {
            var isOwn = !index.IsUnique && DesignEdits.IndexOf(wanted.ForeignKeys, key => IsSame(key.Columns, index.Parts)) >= 0;
            var match = isOwn ? DesignEdits.IndexOf(stored.Indexes, other => !other.IsUnique && IsSame(other.Parts, index.Parts)) : -1;
            return match < 0 ? index : stored.Indexes[match];
        }),
    };

    /// <summary>Keeps the stored names of ReactiveDB keys that nobody named. Such a key gets a name when its table is written again.</summary>
    /// <param name="wanted">Requested table.</param>
    /// <param name="stored">Stored table.</param>
    /// <returns>The keys.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static KeyModel[] NativeKeys(TableModel wanted, TableModel stored) => SqlList.Map(wanted.Keys, key =>
    {
        var match = DesignEdits.IndexOf(stored.Keys, other => other.IsPrimary == key.IsPrimary && SqlList.Same(other.Columns, key.Columns, StringComparer.OrdinalIgnoreCase));
        return match >= 0 && (IsUnnamed(key, wanted.Item.Name) || IsUnnamed(stored.Keys[match], stored.Item.Name)) ? key with { Name = stored.Keys[match].Name } : key;
    });

    /// <summary>Lets a unique key and a unique index on the same columns count as the same.</summary>
    /// <param name="wanted">Requested table.</param>
    /// <param name="stored">Stored table.</param>
    /// <returns>The requested table.</returns>
    internal static TableModel UniqueKeys(TableModel wanted, TableModel stored)
    {
        var keys = new List<KeyModel>();
        var indexes = new List<IndexModel>();
        foreach (var key in wanted.Keys)
        {
            var match = key.IsPrimary || Find(stored.Keys, key.Columns) ? -1 : DesignEdits.IndexOf(stored.Indexes, index => IsUnique(index, key.Columns));
            if (match < 0)
            {
                keys.Add(key);
            }
            else if (!SqlList.Contains(wanted.Indexes, stored.Indexes[match]))
            {
                indexes.Add(stored.Indexes[match]);
            }
        }

        foreach (var index in wanted.Indexes)
        {
            var match = Find(wanted.Keys, index.Parts) || SqlList.Contains(stored.Indexes, index) ? -1 : DesignEdits.IndexOf(stored.Keys, key => IsUnique(index, key.Columns));
            if (match < 0)
            {
                indexes.Add(index);
            }
            else
            {
                keys.Add(stored.Keys[match]);
            }
        }

        return wanted with { Keys = keys, Indexes = indexes };
    }

    /// <summary>Reports whether nobody chose the name of a ReactiveDB key.</summary>
    /// <param name="key">Key.</param>
    /// <param name="table">Table name.</param>
    /// <returns>Whether the key has no name, or the one that it gets automatically.</returns>
    private static bool IsUnnamed(KeyModel key, string table) => string.IsNullOrEmpty(key.Name) || NativeNames.IsGenerated(key.Name, table) || key.Name == NativeNames.Key(key, table, []);

    /// <summary>Aligns a column.</summary>
    /// <param name="wanted">Requested column.</param>
    /// <param name="forms">Both tables.</param>
    /// <param name="position">Position in the source.</param>
    /// <param name="index">Position in the stored table.</param>
    /// <returns>The requested column.</returns>
    private static ColumnModel Column(ColumnModel wanted, TableForms forms, int position, int index)
    {
        var (source, stored) = (forms.Source.Columns[position], forms.Stored.Columns[index]);
        var (spelled, own, back) = (forms.Spelled.Columns[index], forms.SourceSpelled.Columns[position], forms.StoredBack.Columns[index]);
        var isSameType = IsSameName(wanted.Type, spelled.Type) || IsSameName(own.Type, back.Type) || HoldsDocuments(wanted, forms.Stored, stored);
        var column = wanted with
        {
            Original = stored.Name,
            Type = isSameType ? stored.Type : wanted.Type,
            Default = IsSameValue(wanted.Default, spelled.Default, source.Default) || (isSameType && IsSameValue(own.Default, back.Default, null)) ? stored.Default : wanted.Default,
            Computed = IsSameValue(wanted.Computed, spelled.Computed, source.Computed) ? stored.Computed : wanted.Computed,
        };
        return DesignEdits.IsNumbered(source) && DesignEdits.IsNumbered(stored) ? column with { IsIdentity = stored.IsIdentity, Default = stored.Default } : column;
    }

    /// <summary>Recognizes how MariaDB stores a JSON column, which is a long text with a condition.</summary>
    /// <param name="wanted">Wanted column.</param>
    /// <param name="table">Stored table.</param>
    /// <param name="column">Stored column.</param>
    /// <returns>Whether both columns are for JSON.</returns>
    private static bool HoldsDocuments(ColumnModel wanted, TableModel table, ColumnModel column) => IsSameName(wanted.Type, "JSON")
        && IsSameName(column.Type, "longtext")
        && DesignEdits.IndexOf(table.Checks, check => check.Expression.StartsWith("json_valid(", StringComparison.OrdinalIgnoreCase) && SqlExpression.Mentions(check.Expression, column.Name)) >= 0;

    /// <summary>Compares two names without letter case.</summary>
    /// <param name="left">First name.</param>
    /// <param name="right">Second name.</param>
    /// <returns>Whether they are the same.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool IsSameName(string left, string right) => left.Equals(right, StringComparison.OrdinalIgnoreCase);

    /// <summary>Compares two values. A number can have further zeros after the decimal point.</summary>
    /// <param name="wanted">Requested value, or null.</param>
    /// <param name="stored">Stored value, or null.</param>
    /// <param name="source">Value that the requested one comes from, or null.</param>
    /// <returns>Whether they are the same, or the requested one is not known because the target cannot have it.</returns>
    private static bool IsSameValue(string? wanted, string? stored, string? source) => wanted is null || stored is null
        ? wanted is null && source is not null && !IsSameName(source, "NULL")
        : StructureText.IsSame(wanted, stored) || (Number(wanted) is { } number && number == Number(stored));

    /// <summary>Reads a number.</summary>
    /// <param name="text">Text.</param>
    /// <returns>The number, or null.</returns>
    private static decimal? Number(string text) => decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var number) ? number : null;

    /// <summary>Replaces requested parts with the stored ones that mean the same.</summary>
    /// <typeparam name="T">Kind of part.</typeparam>
    /// <param name="wanted">Requested parts.</param>
    /// <param name="stored">Stored parts, each with the spelling of the requested ones or null when it has none.</param>
    /// <param name="isSame">Compares two parts.</param>
    /// <param name="keepsOthers">Whether stored parts without counterpart stay.</param>
    /// <returns>The parts.</returns>
    private static List<T> Parts<T>(IReadOnlyList<T> wanted, IReadOnlyList<(T Part, T? Spelled)> stored, Func<T, T, bool> isSame, bool keepsOthers)
        where T : class
    {
        var remaining = new List<(T Part, T? Spelled)>(stored);
        var parts = new List<T>(wanted.Count);
        foreach (var part in wanted)
        {
            var index = remaining.FindIndex(other => other.Spelled is { } spelled && isSame(part, spelled));
            parts.Add(index < 0 ? part : remaining[index].Part);
            if (index >= 0)
            {
                remaining.RemoveAt(index);
            }
        }

        foreach (var (part, spelled) in remaining)
        {
            if (keepsOthers || spelled is null)
            {
                parts.Add(part);
            }
        }

        return parts;
    }

    /// <summary>Compares two references without their actions.</summary>
    /// <param name="left">First reference.</param>
    /// <param name="right">Second reference.</param>
    /// <returns>Whether they connect the same columns.</returns>
    private static bool IsSame(ForeignKeyModel left, ForeignKeyModel right) =>
        left.Target.Name.Equals(right.Target.Name, StringComparison.OrdinalIgnoreCase)
        && (left.Target.Schema is null || right.Target.Schema is null || left.Target.Schema.Equals(right.Target.Schema, StringComparison.OrdinalIgnoreCase))
        && IsSame(left.Columns, right.Columns)
        && (left.TargetColumns.Count == 0 || right.TargetColumns.Count == 0 || IsSame(left.TargetColumns, right.TargetColumns));

    /// <summary>Compares two lists of columns.</summary>
    /// <param name="left">First list.</param>
    /// <param name="right">Second list.</param>
    /// <returns>Whether the names are the same.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool IsSame(IReadOnlyList<string> left, IReadOnlyList<string> right) => SqlList.Same(left, right, StringComparer.OrdinalIgnoreCase);

    /// <summary>Normalizes the action of a reference.</summary>
    /// <param name="action">Action, or null.</param>
    /// <returns>The action, or null when the change is refused.</returns>
    private static string? Action(string? action) => action?.ToUpperInvariant() is { } name and not ("NO ACTION" or "RESTRICT") ? name : null;

    /// <summary>Finds a key on the same columns.</summary>
    /// <param name="keys">Keys.</param>
    /// <param name="columns">Columns.</param>
    /// <returns>Whether there is one.</returns>
    private static bool Find(IReadOnlyList<KeyModel> keys, IReadOnlyList<string> columns) => DesignEdits.IndexOf(keys, key => IsSame(key.Columns, columns)) >= 0;

    /// <summary>Reports whether an index keeps the values of some columns apart.</summary>
    /// <param name="index">Index.</param>
    /// <param name="columns">Columns.</param>
    /// <returns>Whether it does.</returns>
    private static bool IsUnique(IndexModel index, IReadOnlyList<string> columns) => index is { IsUnique: true, Filter: null } && IsSame(index.Parts, columns);
}
