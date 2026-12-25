// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Keeps requested changes when the stored table changed in the meantime.</summary>
internal static class DesignMerge
{
    /// <summary>Applies the requested changes to a newer stored table. Parts that others added or removed are added or removed in the request too.</summary>
    /// <param name="before">Stored definition that the request started from.</param>
    /// <param name="stored">Stored definition now.</param>
    /// <param name="requested">Requested definition.</param>
    /// <returns>The requested definition with the names of the newer stored columns.</returns>
    internal static TableModel Merge(TableModel before, TableModel stored, TableModel requested) => requested with
    {
        Columns = Columns(before, stored, requested),
        Keys = Parts(before.Keys, stored.Keys, requested.Keys, Identify),
        ForeignKeys = Parts(before.ForeignKeys, stored.ForeignKeys, requested.ForeignKeys, Identify),
        Checks = Parts(before.Checks, stored.Checks, requested.Checks, Identify),
        Indexes = Parts(before.Indexes, stored.Indexes, requested.Indexes, static index => index.Name),
        Triggers = Parts(before.Triggers, stored.Triggers, requested.Triggers, static trigger => trigger.Name),
        Comment = requested.Comment == before.Comment ? stored.Comment : requested.Comment,
        Rows = stored.Rows,
        IsExactCount = stored.IsExactCount,
        ReferencedBy = stored.ReferencedBy,
        Definition = stored.Definition,
    };

    /// <summary>Identifies a key by what it does, because the source chooses a name for a key without one.</summary>
    /// <param name="key">Primary or unique key.</param>
    /// <returns>A text that no other key of the table has.</returns>
    internal static string Identify(KeyModel key) => $"{key.IsPrimary} {string.Join('\n', key.Columns)}";

    /// <summary>Identifies a reference by what it does, because the source chooses a name for a reference without one.</summary>
    /// <param name="key">Reference.</param>
    /// <returns>A text that no other reference of the table has.</returns>
    internal static string Identify(ForeignKeyModel key) => $"{string.Join('\n', key.Columns)}\n\n{key.Target.Schema}\n{key.Target.Name}";

    /// <summary>Identifies a check by its condition, because the source chooses a name for a check without one.</summary>
    /// <param name="check">Check.</param>
    /// <returns>A text that no other check of the table has.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Identify(CheckModel check) => check.Expression;

    /// <summary>Merges the columns.</summary>
    /// <param name="before">Stored definition that the request started from.</param>
    /// <param name="stored">Stored definition now.</param>
    /// <param name="requested">Requested definition.</param>
    /// <returns>The columns.</returns>
    private static List<ColumnModel> Columns(TableModel before, TableModel stored, TableModel requested)
    {
        var columns = new List<ColumnModel>(requested.Columns.Count);
        foreach (var column in requested.Columns)
        {
            if (Column(before, stored, column) is { } merged)
            {
                columns.Add(merged);
            }
        }

        foreach (var column in stored.Columns)
        {
            var isKnown = before.Column(column.Name) is not null || columns.Exists(other => other.Original == column.Name);
            if (!isKnown)
            {
                columns.Add(column);
            }
        }

        return columns;
    }

    /// <summary>Merges one column.</summary>
    /// <param name="before">Stored definition that the request started from.</param>
    /// <param name="stored">Stored definition now.</param>
    /// <param name="requested">Requested column.</param>
    /// <returns>The column, or null when someone else removed it and this request does not change it.</returns>
    private static ColumnModel? Column(TableModel before, TableModel stored, ColumnModel requested)
    {
        var known = requested.Original is { } name ? before.Column(name) : null;
        if (Original(stored, requested) is not { } original)
        {
            return known == requested ? null : requested with { Original = null };
        }

        return (known is null ? requested : Combine(known, stored.Column(original)!, requested)) with { Original = original };
    }

    /// <summary>Takes everything that the request did not change from the newer stored column.</summary>
    /// <param name="before">Stored column that the request started from.</param>
    /// <param name="stored">Stored column now.</param>
    /// <param name="requested">Requested column.</param>
    /// <returns>The column.</returns>
    private static ColumnModel Combine(ColumnModel before, ColumnModel stored, ColumnModel requested) => requested with
    {
        Type = requested.Type == before.Type ? stored.Type : requested.Type,
        Storage = requested.Type == before.Type ? stored.Storage : requested.Storage,
        Required = requested.Required == before.Required ? stored.Required : requested.Required,
        Default = requested.Default == before.Default ? stored.Default : requested.Default,
        IsIdentity = requested.IsIdentity == before.IsIdentity ? stored.IsIdentity : requested.IsIdentity,
        Computed = requested.Computed == before.Computed ? stored.Computed : requested.Computed,
        Comment = requested.Comment == before.Comment ? stored.Comment : requested.Comment,
    };

    /// <summary>Finds the stored name of a requested column.</summary>
    /// <param name="stored">Definition in the source.</param>
    /// <param name="column">Requested column.</param>
    /// <returns>The name, or null when the column is new.</returns>
    private static string? Original(TableModel stored, ColumnModel column)
    {
        if (stored.Column(column.Name) is not null)
        {
            return column.Name;
        }

        return column.Original is { } original && stored.Column(original) is not null ? original : null;
    }

    /// <summary>Merges the parts of one kind.</summary>
    /// <typeparam name="T">Kind of part.</typeparam>
    /// <param name="before">Parts that the request started from.</param>
    /// <param name="stored">Parts that are stored now.</param>
    /// <param name="requested">Requested parts.</param>
    /// <param name="identify">Creates a text that identifies a part.</param>
    /// <returns>The parts.</returns>
    private static List<T> Parts<T>(IReadOnlyList<T> before, IReadOnlyList<T> stored, IReadOnlyList<T> requested, Func<T, string> identify)
    {
        var known = Texts(before, identify);
        var current = Texts(stored, identify);
        var wanted = Texts(requested, identify);
        var parts = new List<T>(requested.Count);
        foreach (var part in requested)
        {
            var text = identify(part);
            if (current.Contains(text) || !known.Contains(text))
            {
                parts.Add(part);
            }
        }

        foreach (var part in stored)
        {
            var text = identify(part);
            if (!known.Contains(text) && !wanted.Contains(text))
            {
                parts.Add(part);
            }
        }

        return parts;
    }

    /// <summary>Lists the texts that identify parts.</summary>
    /// <typeparam name="T">Kind of part.</typeparam>
    /// <param name="parts">Parts.</param>
    /// <param name="identify">Creates a text that identifies a part.</param>
    /// <returns>The texts.</returns>
    private static HashSet<string> Texts<T>(IReadOnlyList<T> parts, Func<T, string> identify)
    {
        var texts = new HashSet<string>(StringComparer.Ordinal);
        foreach (var part in parts)
        {
            _ = texts.Add(identify(part));
        }

        return texts;
    }
}
