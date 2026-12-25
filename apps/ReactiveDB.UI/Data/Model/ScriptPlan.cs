// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Model;

/// <summary>Orders and converts definitions, so that every entry exists before something refers to it.</summary>
internal sealed class ScriptPlan
{
    /// <summary>Main schema of the ReactiveDB engine.</summary>
    private const string MainSchema = "main";

    /// <summary>Schemas that exist in every new database.</summary>
    private static readonly FrozenSet<string> Standard = FrozenSet.Create(StringComparer.OrdinalIgnoreCase, [MainSchema, "public", "dbo"]);

    /// <summary>Definitions of the source.</summary>
    private readonly ModelContents _contents;

    /// <summary>Dialect of the source.</summary>
    private readonly ISqlDialect _source;

    /// <summary>What the script contains.</summary>
    private readonly ScriptOptions _options;

    /// <summary>Converts definitions, or null when the script has the dialect of the source.</summary>
    private readonly ModelTranslator? _translator;

    /// <summary>Names of tables in a circle of references.</summary>
    private readonly HashSet<string> _circular = [];

    /// <summary>What the script leaves out.</summary>
    private readonly List<string> _notes = [];

    /// <summary>Names of all tables and views.</summary>
    private readonly HashSet<string> _relations = NativeWords.Set();

    /// <summary>Initializes a new instance of the <see cref="ScriptPlan"/> class.</summary>
    /// <param name="contents">Definitions of the source.</param>
    /// <param name="session">Source.</param>
    /// <param name="options">What the script contains.</param>
    internal ScriptPlan(ModelContents contents, IDataSession session, ScriptOptions options)
    {
        (_contents, _source, _options) = (contents, session.Dialect, options);
        var isFile = session is FileSession;
        _translator = options.Target == _source && !isFile ? null : new(_source, options.Target, contents.Tables, isFile);
        Tables = CreateTables();
        var order = new ScriptOrder(ReadEntries());
        Functions = order.TakeNeeded(Tables);
        Entries = order.TakeRest();
        _notes.AddRange(_translator?.Notes ?? []);
        NoteOthers();
        CanDrop = options.Target != SqlDialects.Native || _circular.Count == 0;
        if (options.HasDrops && !CanDrop)
        {
            _notes.Add("DROP statements are left out, because ReactiveDB cannot remove tables that refer to each other. Run this script in an empty database.");
        }
    }

    /// <summary>Gets the tables, referenced ones first.</summary>
    internal IReadOnlyList<ScriptTable> Tables { get; }

    /// <summary>Gets the functions that the tables need.</summary>
    internal IReadOnlyList<ScriptEntry> Functions { get; }

    /// <summary>Gets the views and the other functions, those that others use first.</summary>
    internal IReadOnlyList<ScriptEntry> Entries { get; }

    /// <summary>Gets the tables that another one refers to before it exists, so that neither can be removed first.</summary>
    internal IReadOnlySet<string> Circular => _circular;

    /// <summary>Gets a value indicating whether the script has the dialect of the source.</summary>
    internal bool IsSame => _translator is null;

    /// <summary>Gets a value indicating whether the target can remove the tables.</summary>
    internal bool CanDrop { get; }

    /// <summary>Gets what the script leaves out or changes.</summary>
    internal IReadOnlyList<string> Notes => _notes;

    /// <summary>Gets the sequences that replace automatic numbers.</summary>
    internal IReadOnlyList<(TableModel Table, string Column, CatalogItem Sequence)> NewSequences => _translator?.Sequences ?? [];

    /// <summary>Gets the sequences of the source that the script creates.</summary>
    internal IReadOnlyList<SequenceDetails> Sequences => IsSame ? _contents.Sequences : [];

    /// <summary>Lists the schemas that a new database does not have.</summary>
    /// <returns>Schema names in order.</returns>
    internal SortedSet<string> Schemas()
    {
        var schemas = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var table in Tables)
        {
            Add(table.Written.Item.Schema);
        }

        foreach (var entry in IsSame ? [.. Functions, .. Entries] : Array.Empty<ScriptEntry>())
        {
            Add(entry.Item.Schema);
        }

        foreach (var sequence in Sequences)
        {
            Add(sequence.Item.Schema);
        }

        return schemas;

        void Add(string? schema)
        {
            if (schema is not null && !Standard.Contains(schema) && (_options.Target.Features & DialectFeatures.Schemas) != 0)
            {
                _ = schemas.Add(schema);
            }
        }
    }

    /// <summary>Reports whether a view or function has to be removed before the tables, or before it is created again.</summary>
    /// <param name="entry">View or function with a known statement.</param>
    /// <returns>Whether it is a view, a function whose statement cannot replace an existing one, or one that can keep a table from being removed.</returns>
    internal bool MustDrop(ScriptEntry entry) => entry.View is not null || !entry.CanReplace || (!entry.IsTrigger && entry.Uses(_relations));

    /// <summary>Finds the statement of a definition, or notes why there is none.</summary>
    /// <param name="item">Catalog entry.</param>
    /// <param name="write">Writes the statements.</param>
    /// <returns>The statements, empty when the target cannot have the entry.</returns>
    internal IReadOnlyList<DesignStep> Try(CatalogItem item, Func<IReadOnlyList<DesignStep>> write)
    {
        try
        {
            return write();
        }
        catch (ArgumentException error)
        {
            _notes.Add($"{item.Name} is not written: {error.Message}");
            return [];
        }
    }

    /// <summary>Adds something that the script leaves out.</summary>
    /// <param name="note">A sentence.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Note(string note) => _notes.Add(note);

    /// <summary>Orders and converts the tables.</summary>
    /// <returns>Referenced tables first.</returns>
    private List<ScriptTable> CreateTables()
    {
        var stored = new List<TableModel>();
        foreach (var table in _contents.Tables)
        {
            if (table.Item.Kind is CatalogKind.Table)
            {
                stored.Add(table);
            }
        }

        var names = new HashSet<(string? Schema, string Name)>();
        foreach (var table in stored)
        {
            _ = names.Add((table.Item.Schema, table.Item.Name));
        }

        var created = new HashSet<(string? Schema, string Name)>();
        var tables = new List<ScriptTable>(stored.Count);
        foreach (var table in TableOrder.Sort(stored))
        {
            tables.Add(Create(table, names, created));
            _ = created.Add((table.Item.Schema, table.Item.Name));
        }

        return tables;
    }

    /// <summary>Converts one table.</summary>
    /// <param name="table">Definition in the source.</param>
    /// <param name="names">All tables of the script.</param>
    /// <param name="created">Tables that exist when this one is created.</param>
    /// <returns>The table.</returns>
    private ScriptTable Create(TableModel table, HashSet<(string? Schema, string Name)> names, HashSet<(string? Schema, string Name)> created)
    {
        var written = _translator?.Convert(table) ?? table;
        var now = new List<ForeignKeyModel>();
        var late = new List<ForeignKeyModel>();
        for (var index = 0; index < table.ForeignKeys.Count; index++)
        {
            var (target, key) = (table.ForeignKeys[index].Target, written.ForeignKeys[index]);
            var name = (target.Schema ?? table.Item.Schema, target.Name);
            var isSelf = name == (table.Item.Schema, table.Item.Name);
            if (!names.Contains(name))
            {
                _notes.Add($"{table.Item.Name} refers to {target.Name}, which this script does not create.");
            }

            if (!names.Contains(name) || !MustWait(isSelf, created.Contains(name)))
            {
                now.Add(key);
                continue;
            }

            late.Add(key with { Name = key.Name ?? $"fk_{table.Item.Name}_{string.Join('_', key.Columns)}" });
            _ = isSelf || _circular.Add(_options.Target.Relation(key.Target));
        }

        written = written with { ForeignKeys = now };
        return new(table, written, late, Try(table.Item, () => _options.Target.Create(written)));
    }

    /// <summary>Reports whether a reference must be added after all tables and rows.</summary>
    /// <param name="isSelf">Whether the table refers to itself. Its rows can then refer to later ones.</param>
    /// <param name="exists">Whether the other table exists before this one.</param>
    /// <returns>Whether it must wait. SQLite accepts references to later tables and rows, but cannot add one to a table.</returns>
    private bool MustWait(bool isSelf, bool exists) => _options.Target != SqlDialects.Sqlite && (isSelf ? _options.HasRows : !exists);

    /// <summary>Lists the views, and the functions when the target can have them.</summary>
    /// <returns>Entries in any order.</returns>
    private List<ScriptEntry> ReadEntries()
    {
        var entries = new List<ScriptEntry>();
        foreach (var table in _contents.Tables)
        {
            _ = _relations.Add(table.Item.Name);
            if (table.Item.Kind is CatalogKind.View)
            {
                entries.Add(new(table.Item, table.Definition, table));
            }
        }

        // One statement of ReactiveDB creates every form of a function.
        var written = new HashSet<(string? Schema, string Name, string? Definition)>();
        foreach (var routine in IsSame ? _contents.Routines : [])
        {
            if (written.Add((routine.Item.Schema, routine.Item.Name, routine.Definition)))
            {
                entries.Add(new(routine.Item, routine.Definition) { IsTrigger = routine.Returns is "trigger" or "event_trigger" });
            }
        }

        return entries;
    }

    /// <summary>Notes the entries that another dialect cannot have.</summary>
    private void NoteOthers()
    {
        if (IsSame)
        {
            return;
        }

        foreach (var view in Entries)
        {
            _notes.Add($"The view {view.Item.Name} is only written as a comment, because its query can need changes for {_options.TargetName}.");
        }

        foreach (var sequence in _contents.Sequences)
        {
            if (!IsNumbering(sequence))
            {
                _notes.Add($"The sequence {sequence.Item.Name} is not written.");
            }
        }

        foreach (var routine in _contents.Routines)
        {
            _notes.Add($"The function {routine.Item.Name} is not written, because its code belongs to the source.");
        }
    }

    /// <summary>Reports whether a sequence numbers the rows of a table, which the target does in its own way.</summary>
    /// <param name="sequence">Sequence.</param>
    /// <returns>Whether a column uses it.</returns>
    private bool IsNumbering(SequenceDetails sequence)
    {
        if (sequence.Owner is not null)
        {
            return true;
        }

        foreach (var table in Tables)
        {
            foreach (var column in table.Stored.Columns)
            {
                if (PortableDefault.SequenceOf(column.Default) == sequence.Item.Name)
                {
                    return true;
                }
            }
        }

        return false;
    }
}
