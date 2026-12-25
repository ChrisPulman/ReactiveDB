// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>A table or view whose facts arrive from several catalog queries.</summary>
/// <param name="item">Catalog entry.</param>
internal sealed class TableDraft(CatalogItem item)
{
    /// <summary>Referencing columns of the last foreign key.</summary>
    private List<string> _sources = [];

    /// <summary>Referenced columns of the last foreign key.</summary>
    private List<string> _targets = [];

    /// <summary>Columns of the last key.</summary>
    private List<string> _keyColumns = [];

    /// <summary>Catalog name of the last key.</summary>
    private string? _keyName;

    /// <summary>Catalog name of the last foreign key.</summary>
    private string? _referenceName;

    /// <summary>Gets the catalog entry.</summary>
    internal CatalogItem Item { get; } = item;

    /// <summary>Gets the columns in order.</summary>
    internal List<ColumnModel> Columns { get; } = [];

    /// <summary>Gets the primary key, then unique constraints.</summary>
    internal List<KeyModel> Keys { get; } = [];

    /// <summary>Gets the references to other tables.</summary>
    internal List<ForeignKeyModel> ForeignKeys { get; } = [];

    /// <summary>Gets the row conditions.</summary>
    internal List<CheckModel> Checks { get; } = [];

    /// <summary>Gets the indexes.</summary>
    internal List<IndexDraft> Indexes { get; } = [];

    /// <summary>Gets the triggers.</summary>
    internal List<TriggerModel> Triggers { get; } = [];

    /// <summary>Gets the column definitions as SQL.</summary>
    internal List<string> Clauses { get; } = [];

    /// <summary>Gets the constraints as SQL when the source writes them itself.</summary>
    internal List<string> Constraints { get; } = [];

    /// <summary>Gets statements that follow the definition, such as comments.</summary>
    internal List<string> Statements { get; } = [];

    /// <summary>Gets or sets the text before the columns, such as <c>CREATE TABLE a.b</c>, or null when it is not needed.</summary>
    internal string? Opening { get; set; }

    /// <summary>Gets or sets the text after the columns, or null.</summary>
    internal string? Closing { get; set; }

    /// <summary>Gets or sets the statement that recreates the relation without its indexes, or null.</summary>
    internal string? Definition { get; set; }

    /// <summary>Gets or sets the line between the definition and later statements, or null when they can follow each other.</summary>
    internal string? Separator { get; set; }

    /// <summary>Gets or sets a value indicating whether <see cref="Definition"/> already creates the indexes.</summary>
    internal bool HasCompleteDefinition { get; set; }

    /// <summary>Gets or sets the number of rows, or null.</summary>
    internal long? Rows { get; set; }

    /// <summary>Gets or sets a value indicating whether the number of rows is exact.</summary>
    internal bool IsExactCount { get; set; }

    /// <summary>Gets or sets the storage size, or null.</summary>
    internal long? Bytes { get; set; }

    /// <summary>Gets or sets the comment, or null.</summary>
    internal string? Comment { get; set; }

    /// <summary>Gets or sets why the relation cannot be read or edited, or null.</summary>
    internal string? ReadOnlyReason { get; set; }

    /// <summary>Adds the next column of a key, starting a new key when its name changes.</summary>
    /// <param name="name">Catalog name of the key.</param>
    /// <param name="isPrimary">Whether it is the primary key.</param>
    /// <param name="column">Column name.</param>
    /// <param name="method">How the server stores the key, or null for the usual way.</param>
    /// <returns>Whether a new key started.</returns>
    internal bool AddKey(string name, bool isPrimary, string column, string? method = null)
    {
        var isNew = _keyName != name;
        if (isNew)
        {
            _keyName = name;
            _keyColumns = [];
            AddKey(new(name, isPrimary, _keyColumns) { Method = method });
        }

        _keyColumns.Add(column);
        return isNew;
    }

    /// <summary>Adds a complete key, keeping the primary key first.</summary>
    /// <param name="key">Primary key or unique constraint.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void AddKey(KeyModel key) => Keys.Insert(key.IsPrimary ? 0 : Keys.Count, key);

    /// <summary>Adds the next column pair of a foreign key, starting a new one when its name changes.</summary>
    /// <param name="name">Catalog name that groups the rows.</param>
    /// <param name="column">Referencing column.</param>
    /// <param name="target">Referenced column, or null when the source does not say.</param>
    /// <param name="create">Creates the reference from its two column lists.</param>
    /// <returns>Whether a new foreign key started.</returns>
    internal bool AddReference(string name, string column, string? target, Func<List<string>, List<string>, ForeignKeyModel> create)
    {
        var isNew = _referenceName != name;
        if (isNew)
        {
            _referenceName = name;
            _sources = [];
            _targets = [];
            ForeignKeys.Add(create(_sources, _targets));
        }

        _sources.Add(column);
        if (target is not null)
        {
            _targets.Add(target);
        }

        return isNew;
    }

    /// <summary>Finds the index that receives the next part.</summary>
    /// <param name="name">Index name.</param>
    /// <param name="isUnique">Whether it rejects duplicates.</param>
    /// <param name="isPrimary">Whether it enforces the primary key.</param>
    /// <returns>The index.</returns>
    internal IndexDraft Index(string name, bool isUnique, bool isPrimary)
    {
        if (Indexes.Count != 0 && Indexes[^1].Name == name)
        {
            return Indexes[^1];
        }

        var index = new IndexDraft(name, isUnique, isPrimary);
        Indexes.Add(index);
        return index;
    }

    /// <summary>Completes the definition.</summary>
    /// <param name="quote">Quotes a name in SQL that the source does not write itself, or null.</param>
    /// <returns>The table.</returns>
    internal TableModel Build(Func<string, string>? quote)
    {
        var indexes = new List<IndexModel>(Indexes.Count);
        foreach (var index in Indexes)
        {
            if (index.IsKey)
            {
                AddKey(new(index.IsPrimary ? null : index.Name, index.IsPrimary, index.Parts));
            }
            else
            {
                indexes.Add(index.Build());
            }
        }

        return new(Item, Columns, Keys, ForeignKeys, Checks, indexes)
        {
            Triggers = Triggers,
            Rows = Rows,
            IsExactCount = IsExactCount,
            Bytes = Bytes,
            Comment = Comment,
            ReadOnlyReason = ReadOnlyReason,
            Definition = DefinitionWriter.Write(this, indexes, quote),
        };
    }
}
