// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Compares two table definitions and lists the changes between them in an order that every source accepts.</summary>
internal sealed class TableDiff
{
    /// <summary>Suffix of a name that is free while two columns exchange names.</summary>
    private const string Temporary = "_renaming";

    /// <summary>Suffix that no column can have. It marks removed columns while definitions are compared.</summary>
    private const string Removed = "\0";

    /// <summary>Source rules.</summary>
    private readonly DiffRules _rules;

    /// <summary>Stored definition.</summary>
    private readonly TableModel _before;

    /// <summary>Changes found so far.</summary>
    private readonly List<TableChange> _changes = [];

    /// <summary>Stored column of each kept column.</summary>
    private readonly Dictionary<string, ColumnModel> _kept;

    /// <summary>Kept columns whose type or requirement changes.</summary>
    private readonly HashSet<string> _changed;

    /// <summary>Kept columns whose type changes.</summary>
    private readonly HashSet<string> _retyped;

    /// <summary>Stored names as they are compared with the requested definition.</summary>
    private readonly SqlRename _comparable;

    /// <summary>Initializes a new instance of the <see cref="TableDiff"/> class.</summary>
    /// <param name="before">Stored definition.</param>
    /// <param name="after">Requested definition.</param>
    /// <param name="rules">Source rules.</param>
    /// <exception cref="ArgumentException">The requested definition has a mistake or needs a change that the source cannot make.</exception>
    internal TableDiff(TableModel before, TableModel after, DiffRules rules)
    {
        _ = TableChecks.ValidateNames(after, rules.Names);
        _rules = rules;
        _before = before;
#if NET11_0_OR_GREATER
        _kept = [with(rules.Names)];
        _changed = [with(rules.Names)];
        _retyped = [with(rules.Names)];
#else
        _kept = new(rules.Names);
        _changed = new(rules.Names);
        _retyped = new(rules.Names);
#endif
        var removed = Match(after);
        Require.That(_kept.Count != 0, "Keep at least one of the stored columns, or create a new table.");
        var renamed = new Dictionary<string, string>(rules.Names);
        foreach (var (name, stored) in _kept)
        {
            if (stored.Name != name)
            {
                renamed.Add(stored.Name, name);
            }
        }

        Renamed = new(renamed, rules.Column);
        var comparable = new Dictionary<string, string>(renamed, rules.Names);
        foreach (var column in removed)
        {
            comparable[column.Name] = column.Name + Removed;
        }

        _comparable = new(comparable, rules.Column);
        var complete = Complete(after, renamed);
        TableChecks.Validate(complete, rules.Names);
        After = MatchOwnReferences(complete);
        Compare(removed);
    }

    /// <summary>Gets the changes in the order in which they are applied.</summary>
    internal IReadOnlyList<TableChange> Changes => _changes;

    /// <summary>Gets the requested definition with current names and implied requirements. <see cref="ColumnModel.Original"/> holds the stored name of every kept column.</summary>
    internal TableModel After { get; }

    /// <summary>Gets the renamed columns.</summary>
    internal SqlRename Renamed { get; }

    /// <summary>Finds the stored definition of a kept column.</summary>
    /// <param name="name">Requested name.</param>
    /// <returns>The stored column, or null for a new one.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal ColumnModel? Stored(string name) => _kept.GetValueOrDefault(name);

    /// <summary>Rejects new columns that leave existing rows without a value.</summary>
    /// <param name="rows">Number of rows, or null when it is unknown.</param>
    /// <exception cref="ArgumentException">A new column requires a value and has no default.</exception>
    internal void RequireDefaults(long? rows)
    {
        foreach (var change in _changes)
        {
            var isComplete = change.Kind is not TableChangeKind.AddColumn || change.Column is not { Required: true, Default: null, IsIdentity: false, Computed: null };
            Require.That(isComplete || rows is null or 0, $"Enter a default for {change.Column?.Name}, because the existing rows need a value.");
        }
    }

    /// <summary>Finds the parenthesis that closes the first one.</summary>
    /// <param name="parts">Parts that start with a parenthesis.</param>
    /// <returns>Its position, or -1.</returns>
    private static int Closing(List<string> parts)
    {
        var depth = 0;
        for (var index = 0; index < parts.Count; index++)
        {
            depth += parts[index] switch { "(" => 1, ")" => -1, _ => 0 };
            if (depth == 0)
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>Normalizes a reference action.</summary>
    /// <param name="action">Action, or null.</param>
    /// <returns>The action, or null for the default.</returns>
    private static string? Action(string? action) => string.IsNullOrWhiteSpace(action) || action.Equals("NO ACTION", StringComparison.OrdinalIgnoreCase)
        ? null
        : action.ToUpperInvariant();

    /// <summary>Finds the primary key.</summary>
    /// <param name="table">Definition.</param>
    /// <returns>The key, or null.</returns>
    private static KeyModel? Primary(TableModel table)
    {
        foreach (var key in table.Keys)
        {
            if (key.IsPrimary)
            {
                return key;
            }
        }

        return null;
    }

    /// <summary>Reports whether names or expressions use one of several columns.</summary>
    /// <param name="expressions">Column names or expressions.</param>
    /// <param name="columns">Columns to find.</param>
    /// <returns>Whether one is used.</returns>
    private static bool Uses(IReadOnlyList<string> expressions, HashSet<string> columns)
    {
        foreach (var expression in expressions)
        {
            if (columns.Contains(expression) || Uses(expression, columns))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Reports whether an expression uses one of several columns.</summary>
    /// <param name="expression">Expression.</param>
    /// <param name="columns">Columns to find.</param>
    /// <returns>Whether one is used.</returns>
    private static bool Uses(string expression, HashSet<string> columns)
    {
        var tokens = new SqlTokens(expression);
        while (tokens.MoveNext())
        {
            if (tokens.Kind is SqlTokenKind.Word or SqlTokenKind.Name && columns.Contains(tokens.Name))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Orders changes by kind and then by discovery.</summary>
    /// <param name="left">First change.</param>
    /// <param name="right">Second change.</param>
    /// <returns>The relative order.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static int Position(TableChange left, TableChange right) => (left.Kind, left.Position).CompareTo((right.Kind, right.Position));

    /// <summary>Finds an equal stored part, preferring the one with the same name.</summary>
    /// <typeparam name="T">Part of a table.</typeparam>
    /// <param name="stored">Stored parts.</param>
    /// <param name="part">Requested part.</param>
    /// <param name="isSame">Compares the content.</param>
    /// <param name="name">Reads the name.</param>
    /// <returns>Its position, or -1.</returns>
    private static int Find<T>(List<T> stored, T part, Func<T, T, bool> isSame, Func<T, string?> name)
    {
        var index = stored.FindIndex(item => name(item) == name(part) && isSame(item, part));
        return index < 0 ? stored.FindIndex(item => isSame(item, part)) : index;
    }

    /// <summary>Removes outer parentheses, needless quotes and repeated white space, so that equal expressions compare equal.</summary>
    /// <param name="expression">Expression, or null.</param>
    /// <returns>Comparable text, or null when there is no expression.</returns>
    private string? Normalize(string? expression)
    {
        if (string.IsNullOrWhiteSpace(expression))
        {
            return null;
        }

        var parts = new List<string>();
        var tokens = new SqlTokens(expression);
        while (tokens.MoveNext())
        {
            parts.Add(tokens.Kind is SqlTokenKind.Name ? Plain(tokens.Name, tokens.Current.ToString()) : tokens.Current.ToString());
        }

        while (parts.Count > 1 && parts[0] is "(" && Closing(parts) == parts.Count - 1)
        {
            parts.RemoveAt(parts.Count - 1);
            parts.RemoveAt(0);
        }

        var text = string.Join(' ', parts);
        return text.Equals("NULL", StringComparison.OrdinalIgnoreCase) ? null : text;
    }

    /// <summary>Removes the quotes of a name that does not need them.</summary>
    /// <param name="name">Name without quotes.</param>
    /// <param name="quoted">Name with quotes.</param>
    /// <returns>The shorter spelling that means the same.</returns>
    private string Plain(string name, string quoted)
    {
        var isExact = _rules.Names.Equals("a", "A") || name.AsSpan().IndexOfAnyInRange('A', 'Z') < 0;
        return isExact && SqlName.IsSimple(name) ? name : quoted;
    }

    /// <summary>Finds the stored column behind each requested column.</summary>
    /// <param name="after">Requested definition.</param>
    /// <returns>Stored columns that are not kept.</returns>
    private List<ColumnModel> Match(TableModel after)
    {
        var usesOriginal = false;
        foreach (var column in after.Columns)
        {
            usesOriginal |= column.Original is not null;
        }

        var removed = new List<ColumnModel>(_before.Columns);
        var names = new Dictionary<string, string>(_rules.Names);
        foreach (var column in after.Columns)
        {
            var source = usesOriginal ? column.Original : column.Name;
            var index = removed.FindIndex(stored => source is not null && (stored.Name == source || (!usesOriginal && _rules.Names.Equals(stored.Name, source))));
            if (index < 0)
            {
                continue;
            }

            var stored = removed[index];
            _kept.Add(column.Name, stored);
            removed.RemoveAt(index);
            if (stored.Name == column.Name)
            {
                continue;
            }

            names.Add(stored.Name, column.Name);
        }

        removed.AddRange(Replaced(after, new(names, _rules.Column)));
        return removed;
    }

    /// <summary>Gives up the stored columns that cannot become the requested ones.</summary>
    /// <param name="after">Requested definition.</param>
    /// <param name="renamed">Renamed columns.</param>
    /// <returns>Stored columns that are removed and added again.</returns>
    private List<ColumnModel> Replaced(TableModel after, SqlRename renamed)
    {
        var replaced = new List<ColumnModel>();
        var locked = Locked(after);
        foreach (var column in after.Columns)
        {
            if (Stored(column.Name) is not { } stored || (Converts(stored, column, renamed) && !Uses(column.Computed ?? string.Empty, locked)))
            {
                continue;
            }

            _ = _kept.Remove(column.Name);
            replaced.Add(stored);
        }

        return replaced;
    }

    /// <summary>Finds the columns that the source cannot change while other columns are computed from them.</summary>
    /// <param name="after">Requested definition.</param>
    /// <returns>Their stored and requested names.</returns>
    private HashSet<string> Locked(TableModel after)
    {
        var names = new HashSet<string>(_rules.Names);
        if (!_rules.LocksComputed)
        {
            return names;
        }

        var primary = Primary(after)?.Columns ?? [];
        foreach (var column in after.Columns)
        {
            if (Stored(column.Name) is not { } stored || (_rules.SameType(stored.Type, column.Type) && (!_rules.LocksColumns || stored.Required == Requires(column, primary))))
            {
                continue;
            }

            _ = names.Add(stored.Name);
            _ = names.Add(column.Name);
        }

        return names;
    }

    /// <summary>Reads the requirement of a requested column, which can follow from its place in the primary key or its numbers.</summary>
    /// <param name="column">Requested column.</param>
    /// <param name="primary">Columns of the primary key.</param>
    /// <returns>Whether the source will reject missing values.</returns>
    private bool Requires(ColumnModel column, IReadOnlyList<string> primary) =>
        column.Required || (_rules.RequiresNumbered && column.IsIdentity) || (_rules.RequiresKeyColumns && SqlList.Contains(primary, column.Name, _rules.Names));

    /// <summary>Reports whether a stored column can become the requested one without being replaced.</summary>
    /// <param name="stored">Stored column.</param>
    /// <param name="column">Requested column.</param>
    /// <param name="renamed">Renamed columns.</param>
    /// <returns>Whether its values stay.</returns>
    private bool Converts(ColumnModel stored, ColumnModel column, SqlRename renamed)
    {
        var before = Normalize(stored.Computed);
        var current = Normalize(renamed.Optional(stored.Computed));
        if (_rules.LocksNames && before != current)
        {
            return false;
        }

        var after = Normalize(column.Computed);
        if (_rules.DerivesComputed && after is not null && stored.Required != column.Required)
        {
            return false;
        }

        return before == after || current == after || (_rules.KeepsComputed && after is null);
    }

    /// <summary>Applies current names and implied requirements to the requested definition.</summary>
    /// <param name="after">Requested definition.</param>
    /// <param name="renamed">Renamed columns.</param>
    /// <returns>The complete definition.</returns>
    private TableModel Complete(TableModel after, Dictionary<string, string> renamed)
    {
        var stale = new Dictionary<string, string>(_rules.Names);
        foreach (var (name, current) in renamed)
        {
            if (after.Column(name) is null)
            {
                stale.Add(name, current);
            }
        }

        var rename = new SqlRename(stale, _rules.Column);
        var keys = SqlList.Map(after.Keys, key => key with { Columns = rename.Names(key.Columns) });
        var primary = Primary(after with { Keys = keys })?.Columns ?? [];
        return after with
        {
            Columns = SqlList.Map(after.Columns, column => column with
            {
                Original = Stored(column.Name)?.Name,
                Type = _rules.DerivesComputed && column.Computed is not null && Stored(column.Name) is { } stored ? stored.Type : column.Type,
                Required = Requires(column, primary),
                Computed = rename.Optional(column.Computed),
            }),
            Keys = keys,
            ForeignKeys = SqlList.Map(after.ForeignKeys, key => Current(key, rename, after.Item) with { Columns = rename.Names(key.Columns) }),
            Checks = SqlList.Map(after.Checks, check => check with { Expression = rename.Text(check.Expression) }),
            Indexes = SqlList.Map(after.Indexes, index => index with
            {
                Parts = SqlList.Map(Ordered(index, new(renamed, _rules.Column)), rename.Part),
                Filter = rename.Optional(index.Filter),
            }),
        };
    }

    /// <summary>Reads the parts of an index with their stored order. A source without index methods has no order either.</summary>
    /// <param name="index">Index.</param>
    /// <param name="renamed">Columns that got another name after the index was stored, or null.</param>
    /// <returns>The parts.</returns>
    private IReadOnlyList<string> Ordered(IndexModel index, SqlRename? renamed) => _rules.DefaultMethod.Length == 0 ? index.Parts : IndexOrder.Read(index, renamed);

    /// <summary>Points a reference to the table itself at its requested name.</summary>
    /// <param name="key">Reference.</param>
    /// <param name="rename">Renamed columns.</param>
    /// <param name="current">Requested entry of the table.</param>
    /// <returns>The current reference.</returns>
    private ForeignKeyModel Current(ForeignKeyModel key, SqlRename rename, CatalogItem current)
    {
        var target = _rules.Relation(key.Target);
        return target == _rules.Relation(_before.Item) || target == _rules.Relation(current)
            ? key with { Target = current, TargetColumns = rename.Names(key.TargetColumns) }
            : key;
    }

    /// <summary>Collects every change.</summary>
    /// <param name="removed">Stored columns that are not kept.</param>
    private void Compare(List<ColumnModel> removed)
    {
        Require.That(_before.Item.Database == After.Item.Database, "A table cannot move to another database.");
        if (_rules.Relation(_before.Item) != _rules.Relation(After.Item) || _before.Item.Name != After.Item.Name)
        {
            Add(new(TableChangeKind.RenameTable, After) { Stored = _before.Item });
        }

        RequireUnused(removed);
        CompareColumns(removed);
        CompareOrder();
        CompareParts();
        CompareReferencing();
        ReleaseReferencing();
        _changes.Sort(Position);
    }

    /// <summary>Records a change. Its position keeps the order of equal kinds when the list is sorted.</summary>
    /// <param name="change">Change.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void Add(TableChange change) => _changes.Add(change with { Position = _changes.Count });

    /// <summary>Collects removed, renamed, changed and added columns.</summary>
    /// <param name="removed">Stored columns that are not kept.</param>
    private void CompareColumns(List<ColumnModel> removed)
    {
        foreach (var column in removed)
        {
            Add(new(TableChangeKind.DropColumn, After) { Before = column });
        }

        CompareNames();
        foreach (var column in After.Columns)
        {
            if (Stored(column.Name) is { } before)
            {
                CompareColumn(before with { Name = column.Name, Required = IsRequired(before, column), Computed = Renamed.Optional(before.Computed) }, column);
            }
            else
            {
                Add(new(TableChangeKind.AddColumn, After) { Column = column });
            }
        }
    }

    /// <summary>Rejects checks, indexes and computed columns that still use a removed column.</summary>
    /// <param name="removed">Stored columns that are not kept.</param>
    private void RequireUnused(List<ColumnModel> removed)
    {
        foreach (var column in removed)
        {
            if (After.Column(column.Name) is not null)
            {
                continue;
            }

            var names = new HashSet<string>([column.Name], _rules.Names);
            foreach (var check in After.Checks)
            {
                Require.That(!Uses(check.Expression, names), $"The check {check.Expression} uses {column.Name}, which is removed. Change or remove the check.");
            }

            foreach (var index in After.Indexes)
            {
                Require.That(!Uses([.. index.Parts, index.Filter ?? string.Empty], names), $"Index {index.Name} uses {column.Name}, which is removed. Change or remove the index.");
            }

            foreach (var other in After.Columns)
            {
                Require.That(!Uses(other.Computed ?? string.Empty, names), $"{other.Name} is computed from {column.Name}, which is removed. Change or remove it.");
            }
        }
    }

    /// <summary>Reads the requirement of a stored column once the keys have changed.</summary>
    /// <param name="before">Stored column.</param>
    /// <param name="column">Requested column.</param>
    /// <returns>Whether the source already rejects missing values.</returns>
    private bool IsRequired(ColumnModel before, ColumnModel column)
    {
        var wasKey = SqlList.Contains(Primary(_before)?.Columns ?? [], before.Name, _rules.Names);
        if (!_rules.KeyOwnsRequirement)
        {
            return before.Required || (_rules.RequiresKeyColumns && wasKey);
        }

        if (SqlList.Contains(Primary(After)?.Columns ?? [], column.Name, _rules.Names))
        {
            return column.Required;
        }

        return wasKey ? !column.Required : before.Required;
    }

    /// <summary>Records a changed column.</summary>
    /// <param name="before">Stored column with its current name.</param>
    /// <param name="column">Requested column.</param>
    private void CompareColumn(ColumnModel before, ColumnModel column)
    {
        if (!_rules.SameType(before.Type, column.Type))
        {
            RequireReferencedType(before, column);
            _ = _retyped.Add(column.Name);
            _ = _changed.Add(column.Name);
        }

        if (before.Required != column.Required)
        {
            _ = _changed.Add(column.Name);
        }

        var isSame = before.IsIdentity == column.IsIdentity
            && (column.IsIdentity || Normalize(before.Default) == Normalize(column.Default))
            && Normalize(before.Computed) == Normalize(column.Computed);
        if (!isSame || _changed.Contains(column.Name))
        {
            Add(new(TableChangeKind.ChangeColumn, After) { Before = before, Column = column });
        }
    }

    /// <summary>Orders renames so that every new name is free, using a temporary name when columns exchange names.</summary>
    private void CompareNames()
    {
        var waiting = new List<(string From, string To)>();
        var used = new HashSet<string>(_rules.Names);
        foreach (var column in After.Columns)
        {
            if (Stored(column.Name) is not { } stored)
            {
                continue;
            }

            _ = used.Add(stored.Name);
            if (stored.Name != column.Name)
            {
                waiting.Add((stored.Name, column.Name));
            }
        }

        while (waiting.Count != 0)
        {
            var index = waiting.FindIndex(rename => !used.Contains(rename.To) || _rules.Names.Equals(rename.From, rename.To));
            var (from, to) = waiting[Math.Max(index, 0)];
            if (index < 0)
            {
                var temporary = from + Temporary;
                waiting[0] = (temporary, to);
                to = temporary;
            }
            else
            {
                waiting.RemoveAt(index);
            }

            _ = used.Remove(from);
            _ = used.Add(to);
            Add(new(TableChangeKind.RenameColumn, After) { Name = from, Column = After.Column(to) ?? new(to, string.Empty) });
        }
    }

    /// <summary>Compares the resulting column order with the requested one.</summary>
    private void CompareOrder()
    {
        var order = new List<string>(After.Columns.Count);
        foreach (var stored in _before.Columns)
        {
            var name = Renamed.Name(stored.Name);
            if (Stored(name) == stored)
            {
                order.Add(name);
            }
        }

        var previous = string.Empty;
        foreach (var column in After.Columns)
        {
            if (Stored(column.Name) is null)
            {
                order.Insert(_rules.AddsInPlace ? order.IndexOf(previous) + 1 : order.Count, column.Name);
            }

            previous = column.Name;
        }

        var requested = SqlList.Map(After.Columns, static column => column.Name);
        if (SqlList.Same(order, requested, StringComparer.Ordinal))
        {
            return;
        }

        if (_rules.MovesColumns)
        {
            Add(new(TableChangeKind.MoveColumns, After) { Order = order });
            return;
        }

        RequireStoredOrder(requested);
    }

    /// <summary>Rejects another column order. A replaced column always moves to the end, so its position is ignored.</summary>
    /// <param name="requested">Requested order.</param>
    private void RequireStoredOrder(string[] requested)
    {
        var stored = SqlList.Map(_before.Columns, static column => column.Name);
        var last = -1;
        string? added = null;
        foreach (var name in requested)
        {
            if (Stored(name) is not { } column)
            {
                added = _before.Column(name) is null ? name : added;
                continue;
            }

            Require.That(added is null, $"{_rules.Source} adds new columns at the end. Move {added} below the other columns.");
            var position = SqlList.IndexOf(stored, column.Name, StringComparer.Ordinal);
            Require.That(position > last, $"{_rules.Source} cannot change the order of columns. Move {name} back to its place.");
            last = position;
        }
    }

    /// <summary>Collects removed, renamed and added keys, references, checks and indexes.</summary>
    private void CompareParts()
    {
        CompareParts(
            (_before.Keys, After.Keys),
            IsSame,
            static key => key.Name,
            (TableChangeKind.DropKey, TableChangeKind.RenameKey, TableChangeKind.AddKey),
            static (change, key) => change with { Key = key });
        CompareParts(
            (_before.Checks, After.Checks),
            IsSame,
            static check => check.Name,
            (TableChangeKind.DropCheck, TableChangeKind.RenameCheck, TableChangeKind.AddCheck),
            static (change, check) => change with { Check = check });
        CompareParts(
            (_before.Indexes, After.Indexes),
            IsSame,
            static index => index.Name,
            (TableChangeKind.DropIndex, TableChangeKind.RenameIndex, TableChangeKind.AddIndex),
            (change, index) => change with { Index = change.Kind is TableChangeKind.AddIndex ? index with { Definition = Renamed.Optional(index.Definition) } : index });
        CompareParts(
            (_before.ForeignKeys, After.ForeignKeys),
            IsSame,
            static key => key.Name,
            (TableChangeKind.DropForeignKey, TableChangeKind.RenameForeignKey, TableChangeKind.AddForeignKey),
            static (change, key) => change with { ForeignKey = key });
    }

    /// <summary>Collects removed, renamed and added parts of one kind.</summary>
    /// <typeparam name="T">Part of a table.</typeparam>
    /// <param name="parts">Stored and requested parts.</param>
    /// <param name="isSame">Compares the content of a stored and a requested part.</param>
    /// <param name="name">Reads the name.</param>
    /// <param name="kinds">Changes to record.</param>
    /// <param name="attach">Adds the part to a change.</param>
    private void CompareParts<T>(
        (IReadOnlyList<T> Stored, IReadOnlyList<T> Requested) parts,
        Func<T, T, bool> isSame,
        Func<T, string?> name,
        (TableChangeKind Drop, TableChangeKind Rename, TableChangeKind Add) kinds,
        Func<TableChange, T, TableChange> attach)
    {
        var remaining = new List<T>(parts.Stored);
        var added = new List<T>();
        foreach (var part in parts.Requested)
        {
            var requested = Chosen(name(part));
            var index = Find(remaining, part, isSame, name);
            var current = index < 0 ? null : Chosen(name(remaining[index]));
            var isRenamed = requested is not null && current != requested;
            var canStay = index >= 0 && (!isRenamed || (current is not null && SqlList.Contains(_rules.Renames, kinds.Rename)));
            if (!canStay)
            {
                added.Add(part);
                continue;
            }

            remaining.RemoveAt(index);
            if (isRenamed)
            {
                Add(attach(new(kinds.Rename, After) { Name = current }, part));
            }
        }

        AddParts(kinds.Drop, remaining, attach);
        AddParts(kinds.Add, added, attach);
    }

    /// <summary>Records one change for each part.</summary>
    /// <typeparam name="T">Part of a table.</typeparam>
    /// <param name="kind">Change.</param>
    /// <param name="parts">Parts.</param>
    /// <param name="attach">Adds the part to a change.</param>
    private void AddParts<T>(TableChangeKind kind, List<T> parts, Func<TableChange, T, TableChange> attach)
    {
        foreach (var part in parts)
        {
            Add(attach(new(kind, After), part));
        }
    }

    /// <summary>Selects a name chosen by a person.</summary>
    /// <param name="name">Name, or null.</param>
    /// <returns>The name, or null when the source generated it.</returns>
    private string? Chosen(string? name) => string.IsNullOrEmpty(name) || _rules.IsGenerated(name, _before.Item.Name) || _rules.IsGenerated(name, After.Item.Name) ? null : name;

    /// <summary>Compares two keys without their names.</summary>
    /// <param name="stored">Stored key.</param>
    /// <param name="key">Requested key.</param>
    /// <returns>Whether the stored key can stay.</returns>
    private bool IsSame(KeyModel stored, KeyModel key) =>
        stored.IsPrimary == key.IsPrimary
        && SqlList.Same(_comparable.Names(stored.Columns), key.Columns, _rules.Names)
        && !(_rules.LocksColumns && Uses(key.Columns, _changed));

    /// <summary>Compares two references without their names.</summary>
    /// <param name="before">Stored reference.</param>
    /// <param name="key">Requested reference.</param>
    /// <returns>Whether the stored reference can stay.</returns>
    private bool IsSame(ForeignKeyModel before, ForeignKeyModel key)
    {
        var stored = Current(before, _comparable, After.Item);
        return SqlList.Same(_comparable.Names(stored.Columns), key.Columns, _rules.Names)
            && SqlList.Same(stored.TargetColumns, key.TargetColumns, _rules.Names)
            && _rules.Relation(stored.Target) == _rules.Relation(key.Target)
            && Action(stored.OnDelete) == Action(key.OnDelete)
            && Action(stored.OnUpdate) == Action(key.OnUpdate)
            && !IsReleased(key);
    }

    /// <summary>Compares two row conditions without their names.</summary>
    /// <param name="stored">Stored condition.</param>
    /// <param name="check">Requested condition.</param>
    /// <returns>Whether the stored condition can stay.</returns>
    private bool IsSame(CheckModel stored, CheckModel check) =>
        Normalize(_comparable.Text(stored.Expression)) == Normalize(check.Expression) && !IsLocked(stored.Expression, [check.Expression]);

    /// <summary>Compares two indexes without their names.</summary>
    /// <param name="stored">Stored index.</param>
    /// <param name="index">Requested index.</param>
    /// <returns>Whether the stored index can stay.</returns>
    private bool IsSame(IndexModel stored, IndexModel index) =>
        stored.IsUnique == index.IsUnique
        && SqlList.Same(SqlList.Map(Ordered(stored, null), part => Part(_comparable.Part(part))), SqlList.Map(index.Parts, Part), _rules.Names)
        && Method(stored.Method) == Method(index.Method)
        && Normalize(_comparable.Optional(stored.Filter)) == Normalize(index.Filter)
        && !IsLocked(stored.Filter, [.. index.Parts, index.Filter ?? string.Empty]);

    /// <summary>Reports whether a reference has to be removed while its columns, its index or the key it points to change.</summary>
    /// <param name="key">Reference.</param>
    /// <returns>Whether the reference has to be created again.</returns>
    private bool IsReleased(ForeignKeyModel key)
    {
        if ((_rules.LocksReferences && Uses(key.Columns, _retyped)) || (_rules.LocksIndexes && IsReleased(key.Columns)))
        {
            return true;
        }

        return _rules.Relation(key.Target) == _rules.Relation(After.Item)
            && ((_rules.LocksReferences && Uses(key.TargetColumns, _retyped)) || (_rules.LocksTargets && IsReleased(key.TargetColumns)));
    }

    /// <summary>Reports whether a key or index on certain columns is removed.</summary>
    /// <param name="columns">Columns of a reference.</param>
    /// <returns>Whether the reference loses the key or index that supports it.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private bool IsReleased(IReadOnlyList<string> columns) => _changes.Exists(change =>
    {
        var parts = change switch
        {
            { IsElsewhere: true } => [],
            { Kind: TableChangeKind.DropKey } => Renamed.Names(change.Key!.Columns),
            { Kind: TableChangeKind.DropIndex } => SqlList.Map(change.Index!.Parts, Renamed.Part),
            _ => [],
        };
        return parts.Count != 0 && (IsSet(parts, columns) || (_rules.LocksIndexes && _rules.Names.Equals(parts[0], columns[0])));
    });

    /// <summary>Reports whether the source needs an expression to be removed while its columns change.</summary>
    /// <param name="stored">Stored expression, or null.</param>
    /// <param name="requested">Requested columns and expressions.</param>
    /// <returns>Whether it has to be created again.</returns>
    private bool IsLocked(string? stored, IReadOnlyList<string> requested) =>
        (_rules.LocksColumns && Uses(requested, _changed)) || (_rules.LocksNames && stored is not null && Renamed.Text(stored) != stored);

    /// <summary>Normalizes a part of an index.</summary>
    /// <param name="part">Column name or expression with its direction.</param>
    /// <returns>Comparable text.</returns>
    private string Part(string part)
    {
        var (expression, direction) = IndexPart.Parse(part);
        return Normalize(expression) + direction;
    }

    /// <summary>Normalizes an index method.</summary>
    /// <param name="method">Method, or null.</param>
    /// <returns>The method.</returns>
    private string Method(string? method) => string.IsNullOrWhiteSpace(method) ? _rules.DefaultMethod : method.ToUpperInvariant();

    /// <summary>Changes the columns of other tables that refer to a column whose type changes, and checks that their keys stay.</summary>
    private void CompareReferencing()
    {
        foreach (var other in _before.ReferencedBy)
        {
            foreach (var key in other.ForeignKeys)
            {
                RequireTarget(other, key);
            }
        }

        if (!_rules.LocksReferences || _retyped.Count == 0)
        {
            return;
        }

        var tables = new ReferencingTables(_rules, _before, After, Renamed);
        foreach (var other in tables.Changed)
        {
            foreach (var change in new TableDiff(other.Before, other.After, _rules with { Refers = null }).Changes)
            {
                Add(change with { IsElsewhere = true });
            }
        }
    }

    /// <summary>Removes the references of other tables while the key that they point to is replaced, and adds them again.</summary>
    private void ReleaseReferencing()
    {
        if (!_rules.LocksTargets)
        {
            return;
        }

        foreach (var other in _before.ReferencedBy)
        {
            foreach (var key in other.ForeignKeys)
            {
                var current = Current(key, Renamed, After.Item);
                if (_rules.Relation(current.Target) != _rules.Relation(After.Item) || !IsReleased(current.TargetColumns) || IsDropped(other.Item, key))
                {
                    continue;
                }

                Add(new(TableChangeKind.DropForeignKey, other) { ForeignKey = key, IsElsewhere = true });
                Add(new(TableChangeKind.AddForeignKey, other) { ForeignKey = current, IsElsewhere = true });
            }
        }
    }

    /// <summary>Reports whether a reference of another table is already removed.</summary>
    /// <param name="table">Referring table.</param>
    /// <param name="key">Reference.</param>
    /// <returns>Whether a change removes it.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private bool IsDropped(CatalogItem table, ForeignKeyModel key) => _changes.Exists(change =>
        change is { Kind: TableChangeKind.DropForeignKey, IsElsewhere: true } && change.Table.Item == table && change.ForeignKey!.Name == key.Name);

    /// <summary>Rejects the loss of a key that another table refers to.</summary>
    /// <param name="other">Referring table.</param>
    /// <param name="key">Its reference.</param>
    /// <exception cref="ArgumentException">The source cannot do what is asked. The message can be shown as it is.</exception>
    private void RequireTarget(TableModel other, ForeignKeyModel key)
    {
        if (_rules.Relation(key.Target) != _rules.Relation(_before.Item))
        {
            return;
        }

        foreach (var name in key.TargetColumns)
        {
            if (_before.Column(name) is { } stored && Stored(Renamed.Name(name)) != stored)
            {
                throw new ArgumentException($"{name} cannot be removed because {other.Item.Name} refers to it. Remove that reference first.");
            }
        }

        var names = Renamed.Names(key.TargetColumns);
        if (IsKey(_before, key.TargetColumns) && !IsKey(After, names))
        {
            throw new ArgumentException($"The key on {string.Join(SqlList.Comma, names)} cannot be removed because {other.Item.Name} refers to it. Remove that reference first.");
        }
    }

    /// <summary>Reports whether columns are unique in a table.</summary>
    /// <param name="table">Definition.</param>
    /// <param name="columns">Referenced columns.</param>
    /// <returns>Whether a key or unique index covers exactly these columns.</returns>
    private bool IsKey(TableModel table, IReadOnlyList<string> columns)
    {
        foreach (var key in table.Keys)
        {
            if (IsSet(key.Columns, columns))
            {
                return true;
            }
        }

        foreach (var index in table.Indexes)
        {
            if (index is { IsUnique: true, Filter: null } && IsSet(index.Parts, columns))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Compares two lists of distinct columns without regard to order.</summary>
    /// <param name="left">First list.</param>
    /// <param name="right">Second list.</param>
    /// <returns>Whether both contain the same columns.</returns>
    private bool IsSet(IReadOnlyList<string> left, IReadOnlyList<string> right) => left.Count == right.Count && new HashSet<string>(left, _rules.Names).SetEquals(right);

    /// <summary>Gives columns that refer to the table itself the type of the key they refer to, unless their type was changed too.</summary>
    /// <param name="table">Requested definition.</param>
    /// <returns>The adjusted definition.</returns>
    private TableModel MatchOwnReferences(TableModel table)
    {
        if (_rules.Refers is not { } refers)
        {
            return table;
        }

        var columns = new List<ColumnModel>(table.Columns);
        foreach (var key in table.ForeignKeys)
        {
            for (var index = 0; index < key.TargetColumns.Count && _rules.Relation(key.Target) == _rules.Relation(table.Item); index++)
            {
                var position = columns.FindIndex(column => _rules.Names.Equals(column.Name, key.Columns[index]));
                var target = columns.Find(column => _rules.Names.Equals(column.Name, key.TargetColumns[index]));
                if (target is not null && Stored(columns[position].Name)?.Type == columns[position].Type && !refers(columns[position].Type, target.Type))
                {
                    columns[position] = columns[position] with { Type = target.Type };
                }
            }
        }

        return table with { Columns = columns };
    }

    /// <summary>Rejects another type for a column that keeps referring to an unchanged table.</summary>
    /// <param name="before">Stored column.</param>
    /// <param name="column">Requested column.</param>
    /// <exception cref="ArgumentException">The source cannot do what is asked. The message can be shown as it is.</exception>
    private void RequireReferencedType(ColumnModel before, ColumnModel column)
    {
        if (_rules.Refers is not { } refers || refers(before.Type, column.Type))
        {
            return;
        }

        foreach (var key in _before.ForeignKeys)
        {
            var index = SqlList.IndexOf(Renamed.Names(key.Columns), column.Name, _rules.Names);
            if (index < 0 || index >= key.TargetColumns.Count || _rules.Relation(key.Target) == _rules.Relation(_before.Item) || !IsKept(key))
            {
                continue;
            }

            throw new ArgumentException(
                $"{column.Name} must have the same type as {key.TargetColumns[index]} in {key.Target.Name}. Change the type there, or remove the reference.");
        }
    }

    /// <summary>Reports whether a stored reference is still requested.</summary>
    /// <param name="stored">Stored reference.</param>
    /// <returns>Whether it stays.</returns>
    private bool IsKept(ForeignKeyModel stored)
    {
        foreach (var key in After.ForeignKeys)
        {
            if (_rules.Relation(key.Target) == _rules.Relation(stored.Target) && SqlList.Same(Renamed.Names(stored.Columns), key.Columns, _rules.Names))
            {
                return true;
            }
        }

        return false;
    }
}
