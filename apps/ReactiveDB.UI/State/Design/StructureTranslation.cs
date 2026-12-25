// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Model;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Writes the tables of one structure as they should be in another one, which can belong to a different database engine.</summary>
internal sealed class StructureTranslation
{
    /// <summary>Kinds of indexes that find and sort whole values.</summary>
    private static readonly FrozenSet<string> OrdinaryMethods = new[] { "BTREE", "HASH", "CLUSTERED", "NONCLUSTERED" }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Rules of the source.</summary>
    private readonly ISqlDialect _source;

    /// <summary>Rules of the target.</summary>
    private readonly ISqlDialect _target;

    /// <summary>Main schemas of both, or null.</summary>
    private readonly (string? Source, string? Target) _home;

    /// <summary>Attached database of the target, or null.</summary>
    private readonly string? _database;

    /// <summary>Converts tables between engines, or null when both use the same one.</summary>
    private readonly ModelTranslator? _translator;

    /// <summary>Initializes a new instance of the <see cref="StructureTranslation"/> class.</summary>
    /// <param name="source">Rules of the source.</param>
    /// <param name="target">Rules of the target.</param>
    /// <param name="home">Main schemas of both, or null.</param>
    /// <param name="database">Attached database of the target, or null.</param>
    /// <param name="tables">Tables of the source.</param>
    internal StructureTranslation(ISqlDialect source, ISqlDialect target, (string? Source, string? Target) home, string? database, IReadOnlyList<TableModel> tables)
    {
        _source = Engine(source);
        _target = target;
        _home = home;
        _database = database;
        _translator = _source == Engine(target) ? null : new(_source, Engine(target), tables, false);
    }

    /// <summary>Gets a value indicating whether both use the same engine.</summary>
    internal bool IsSameEngine => _translator is null;

    /// <summary>Finds the place of an entry in the target.</summary>
    /// <param name="item">Entry of the source.</param>
    /// <returns>The entry.</returns>
    internal CatalogItem Place(CatalogItem item)
    {
        var isHome = item.Schema is null || item.Schema == _home.Source || (Engine(_target).Features & DialectFeatures.Schemas) == 0;
        return new(item.Kind, _translator?.Name(item.Name) ?? item.Name, isHome ? _home.Target : item.Schema, null, _database);
    }

    /// <summary>Writes a view for the target.</summary>
    /// <param name="view">View of the source.</param>
    /// <param name="stored">Stored view, or null when the target has none.</param>
    /// <returns>The requested view.</returns>
    internal TableModel ConvertView(TableModel view, TableModel? stored) => view with { Item = stored?.Item ?? Place(view.Item), Definition = Move(view.Definition) };

    /// <summary>Writes a table for the target.</summary>
    /// <param name="table">Table of the source.</param>
    /// <param name="stored">Stored table, or null when the target has none.</param>
    /// <returns>The requested table, and what could not be converted.</returns>
    internal (TableModel Table, IReadOnlyList<string> Notes) Convert(TableModel table, TableModel? stored)
    {
        var known = _translator?.Notes.Count ?? 0;
        var item = stored?.Item ?? Place(table.Item);
        var converted = _translator?.Convert(table) ?? Move(table);
        var wanted = converted with
        {
            Item = item,
            Columns = SqlList.Map(converted.Columns, static column => Number(column with { Original = null })),
            ForeignKeys = Place(table, converted.ForeignKeys, item),
            Triggers = Triggers(table, stored),
            Definition = null,
            ReferencedBy = [],
            Rows = null,
        };
        var notes = _translator?.Notes.GetRange(known, _translator.Notes.Count - known) ?? [];
        return (stored is null ? wanted : Align(wanted, table, stored), notes);
    }

    /// <summary>Finds the rules that write statements. Data files are read by ReactiveDB.</summary>
    /// <param name="dialect">Rules of a source.</param>
    /// <returns>The rules.</returns>
    private static ISqlDialect Engine(ISqlDialect dialect) => dialect is ReadOnlyDialect ? SqlDialects.Native : dialect;

    /// <summary>Lets the target number a column in its own way.</summary>
    /// <param name="column">Requested column.</param>
    /// <returns>The column.</returns>
    private static ColumnModel Number(ColumnModel column) => DesignEdits.IsNumbered(column) ? column with { IsIdentity = true, Default = null } : column;

    /// <summary>Keeps the numbering of a key of whole numbers, which SQLite does always.</summary>
    /// <param name="wanted">Requested table.</param>
    /// <param name="stored">Stored table.</param>
    /// <returns>The requested table.</returns>
    private static TableModel NumberKey(TableModel wanted, TableModel stored)
    {
        var key = DesignEdits.IndexOf(wanted.Keys, static key => key is { IsPrimary: true, Columns.Count: 1 });
        var index = key < 0 ? -1 : DesignEdits.IndexOf(wanted.Columns, column => column.Name == wanted.Keys[key].Columns[0]);
        var isNumbered = index >= 0
            && wanted.Columns[index].Type.Equals("INTEGER", StringComparison.OrdinalIgnoreCase)
            && stored.Column(wanted.Columns[index].Name) is { IsIdentity: true };
        return isNumbered ? DesignEdits.Set(wanted, index, wanted.Columns[index] with { IsIdentity = true }) : wanted;
    }

    /// <summary>Gives the stored columns the letter case that the requested ones use.</summary>
    /// <param name="wanted">Requested table.</param>
    /// <param name="stored">Stored table.</param>
    /// <param name="dialect">Rules of the target.</param>
    /// <returns>The requested table with the names of the stored columns.</returns>
    private static TableModel Spell(TableModel wanted, TableModel stored, ISqlDialect dialect)
    {
        for (var index = 0; index < wanted.Columns.Count; index++)
        {
            var name = wanted.Columns[index].Name;
            var other = stored.Column(name) is null ? DesignEdits.IndexOf(stored.Columns, column => column.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) : -1;
            if (other >= 0 && wanted.Column(stored.Columns[other].Name) is null)
            {
                wanted = DesignEdits.Rename(wanted, index, stored.Columns[other].Name, dialect);
            }
        }

        return wanted;
    }

    /// <summary>Names an index after the table that gets it.</summary>
    /// <param name="wanted">Requested table.</param>
    /// <param name="table">Table of the source.</param>
    /// <param name="index">Index.</param>
    /// <returns>The name.</returns>
    private static string Name(TableModel wanted, TableModel table, IndexModel index) => wanted.Item.Name == table.Item.Name ? index.Name : DesignNames.Index(wanted, index.Parts, index.Name);

    /// <summary>Converts a stored check to the spelling of converted ones.</summary>
    /// <param name="translator">Converter of the target.</param>
    /// <param name="stored">Stored table.</param>
    /// <param name="check">Stored check.</param>
    /// <returns>The check, or null when it cannot be converted.</returns>
    private static CheckModel? OnlyCheck(ModelTranslator translator, TableModel stored, CheckModel check) =>
        translator.Convert(stored with { Checks = [check], Indexes = [], Triggers = [] }).Checks is [var only] ? only : null;

    /// <summary>Finds an index on the same columns.</summary>
    /// <param name="indexes">Indexes.</param>
    /// <param name="index">Index.</param>
    /// <returns>Whether there is one.</returns>
    private static bool Find(IReadOnlyList<IndexModel> indexes, IndexModel index) =>
        DesignEdits.IndexOf(indexes, other => SqlList.Same(other.Parts, index.Parts, StringComparer.OrdinalIgnoreCase)) >= 0;

    /// <summary>Moves the text of a table to the schema of the target.</summary>
    /// <param name="table">Table of the source.</param>
    /// <returns>The table.</returns>
    private TableModel Move(TableModel table) => _home.Source is null || _home.Target is null || _home.Source == _home.Target
        ? table
        : table with
        {
            Columns = SqlList.Map(table.Columns, column => column with { Default = Move(column.Default), Computed = Move(column.Computed) }),
            Checks = SqlList.Map(table.Checks, check => check with { Expression = Move(check.Expression)! }),
            Indexes = SqlList.Map(table.Indexes, index => index with { Parts = SqlList.Map(index.Parts, part => Move(part)!), Filter = Move(index.Filter) }),
        };

    /// <summary>Moves a text to the schema of the target.</summary>
    /// <param name="sql">Text, or null.</param>
    /// <returns>The text.</returns>
    private string? Move(string? sql) => sql is null ? null : StructureText.Move(sql, _home.Source, _home.Target, _target);

    /// <summary>Lets references lead to the tables of the target.</summary>
    /// <param name="table">Table of the source.</param>
    /// <param name="keys">Converted references in the same order.</param>
    /// <param name="item">Requested table.</param>
    /// <returns>The references.</returns>
    private ForeignKeyModel[] Place(TableModel table, IReadOnlyList<ForeignKeyModel> keys, CatalogItem item)
    {
        var placed = new ForeignKeyModel[keys.Count];
        for (var index = 0; index < placed.Length; index++)
        {
            var target = table.ForeignKeys[index].Target;
            var isOwn = target.Name == table.Item.Name && (target.Schema ?? table.Item.Schema) == table.Item.Schema;
            placed[index] = keys[index] with { Target = isOwn ? item : Place(target with { Schema = target.Schema ?? table.Item.Schema }) };
        }

        return placed;
    }

    /// <summary>Writes the triggers of a table. Their code belongs to one engine, so another engine keeps its own.</summary>
    /// <param name="table">Table of the source.</param>
    /// <param name="stored">Stored table, or null.</param>
    /// <returns>The triggers.</returns>
    private List<TriggerModel> Triggers(TableModel table, TableModel? stored)
    {
        var own = stored?.Triggers ?? [];
        if (!IsSameEngine || (stored is not null && stored.Item.Name != table.Item.Name))
        {
            return [.. own];
        }

        var triggers = new List<TriggerModel>(table.Triggers.Count);
        foreach (var trigger in table.Triggers)
        {
            var moved = trigger with { Definition = Move(trigger.Definition) };
            var index = DesignEdits.IndexOf(own, other => other.Name == moved.Name && StructureText.IsSame(other.Definition, moved.Definition));
            triggers.Add(index < 0 ? moved : own[index]);
        }

        return triggers;
    }

    /// <summary>Gives a requested table the spelling of the stored one.</summary>
    /// <param name="wanted">Requested table.</param>
    /// <param name="table">Table of the source.</param>
    /// <param name="stored">Stored table.</param>
    /// <returns>The requested table.</returns>
    private TableModel Align(TableModel wanted, TableModel table, TableModel stored)
    {
        var translator = IsSameEngine ? null : new ModelTranslator(Engine(_target), Engine(_target), [stored], false);
        wanted = IsSameEngine ? wanted : Spell(wanted, stored, _target);
        wanted = StructureAlignment.Columns(wanted, TableForms.Create(table, _source, stored, Engine(_target)));
        wanted = _target == SqlDialects.Sqlite ? NumberKey(wanted, stored) : wanted;
        if (translator is null && stored.Item.Name == table.Item.Name)
        {
            return _target switch
            {
                _ when _target == SqlDialects.MySql => StructureAlignment.ReferenceIndexes(wanted, stored),
                _ when _target == SqlDialects.Native => wanted with { Keys = StructureAlignment.NativeKeys(wanted, stored) },
                _ => wanted,
            };
        }

        var isKnown = (_source.Features & DialectFeatures.Comments) != 0;
        wanted = wanted with
        {
            Comment = isKnown ? wanted.Comment : stored.Comment,
            Columns = isKnown ? wanted.Columns : SqlList.Map(wanted.Columns, column => column with { Comment = stored.Column(column.Name)?.Comment }),
            Keys = SqlList.Map(wanted.Keys, static key => key with { Name = null }),
            Checks = StructureAlignment.Checks(
                SqlList.Map(wanted.Checks, static check => check with { Name = null }),
                SqlList.Map(stored.Checks, check => (check, translator is null ? check : OnlyCheck(translator, stored, check))),
                wanted.Checks.Count < table.Checks.Count),
            Indexes = StructureAlignment.Indexes(
                SqlList.Map(Chosen(wanted, table, stored), index => index with { Name = Name(wanted, table, index) }),
                SqlList.Map(stored.Indexes, index => (index, translator is null ? index : OnlyIndex(translator, wanted, stored, index))),
                wanted.Indexes.Count < table.Indexes.Count),
            ForeignKeys = StructureAlignment.References(
                SqlList.Map(wanted.ForeignKeys, static key => key with { Name = null }),
                stored.ForeignKeys,
                (_source.Features & DialectFeatures.ReferenceActions) != 0),
        };
        return StructureAlignment.UniqueKeys(wanted, stored);
    }

    /// <summary>
    /// Lists the indexes that matter. MySQL makes its own index for a reference and gives it the name of the reference or its column,
    /// so nobody misses it in a table that does not have it.
    /// </summary>
    /// <param name="wanted">Requested table.</param>
    /// <param name="table">Table of the source.</param>
    /// <param name="stored">Stored table.</param>
    /// <returns>The indexes.</returns>
    private IReadOnlyList<IndexModel> Chosen(TableModel wanted, TableModel table, TableModel stored) => _source != SqlDialects.MySql || IsSameEngine
        ? wanted.Indexes
        : DesignEdits.Without(
            wanted.Indexes,
            index => !Find(stored.Indexes, index) && DesignEdits.IndexOf(table.ForeignKeys, key => key.Name == index.Name || key.Columns[0] == index.Name) >= 0);

    /// <summary>Converts a stored index to the spelling of converted ones. MySQL makes its own index for a reference, which has no counterpart.</summary>
    /// <param name="translator">Converter of the target.</param>
    /// <param name="wanted">Requested table.</param>
    /// <param name="stored">Stored table.</param>
    /// <param name="index">Stored index.</param>
    /// <returns>The index, or null when it cannot be converted.</returns>
    private IndexModel? OnlyIndex(ModelTranslator translator, TableModel wanted, TableModel stored, IndexModel index)
    {
        // The converter knows only ordinary indexes, which an index for words, places or ranges does not replace.
        if (!string.IsNullOrWhiteSpace(index.Method) && !OrdinaryMethods.Contains(index.Method.Trim()))
        {
            return null;
        }

        var isOwn = _target == SqlDialects.MySql && DesignEdits.IndexOf(wanted.ForeignKeys, key => SqlList.Same(key.Columns, index.Parts, StringComparer.OrdinalIgnoreCase)) >= 0;
        var converted = translator.Convert(stored with { Checks = [], Indexes = [index], Triggers = [] }).Indexes;
        return converted is [var only] && (!isOwn || Find(wanted.Indexes, index)) ? only : null;
    }
}
