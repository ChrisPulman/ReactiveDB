// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Model;

/// <summary>Converts definitions to another SQL dialect and notes everything that changes.</summary>
internal sealed class ModelTranslator
{
    /// <summary>Dialect of the definitions.</summary>
    private readonly ISqlDialect _source;

    /// <summary>Dialect that needs them.</summary>
    private readonly ISqlDialect _target;

    /// <summary>Writes defaults.</summary>
    private readonly PortableDefault _defaults;

    /// <summary>Columns that need a type which can be indexed.</summary>
    private readonly HashSet<(string? Schema, string Table, string Column)> _keys = [];

    /// <summary>Names of indexes that were used.</summary>
    private readonly HashSet<string> _indexes = NativeWords.Set();

    /// <summary>Names of data files without their endings.</summary>
    private readonly Dictionary<string, string> _files = [];

    /// <summary>Written names by their name in the source.</summary>
    private readonly Dictionary<string, string> _names = [];

    /// <summary>Names of the source and changed names, which another changed name must not repeat.</summary>
    private readonly HashSet<string> _used = NativeWords.Set();

    /// <summary>Whether tables of several schemas are converted.</summary>
    private readonly bool _hasSchemas;

    /// <summary>Initializes a new instance of the <see cref="ModelTranslator"/> class.</summary>
    /// <param name="source">Dialect of the definitions.</param>
    /// <param name="target">Dialect that needs them.</param>
    /// <param name="tables">All tables that are converted.</param>
    /// <param name="isFile">Whether the tables are data files, whose names lose their endings.</param>
    internal ModelTranslator(ISqlDialect source, ISqlDialect target, IReadOnlyList<TableModel> tables, bool isFile)
    {
        (_source, _target, _defaults) = (source, target, new(target));
        var schemas = new HashSet<string?>();
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var table in tables)
        {
            _ = schemas.Add(table.Item.Schema);
            _ = _used.Add(table.Item.Name);
            foreach (var column in table.Columns)
            {
                _ = _used.Add(column.Name);
            }

            AddKeys(table);
            if (isFile && WithoutEnding(table.Item.Name) is var name && files.Add(name))
            {
                _files[table.Item.Name] = name;
            }
        }

        _hasSchemas = schemas.Count > 1;
    }

    /// <summary>Gets what the other dialect cannot express.</summary>
    internal List<string> Notes { get; } = [];

    /// <summary>Gets the sequences that replace automatic numbers, by table and column of the source.</summary>
    internal List<(TableModel Table, string Column, CatalogItem Sequence)> Sequences { get; } = [];

    /// <summary>Names a relation in the target. The schema is only written when several are converted.</summary>
    /// <param name="relation">Relation of the source.</param>
    /// <returns>The entry in the target.</returns>
    internal CatalogItem Name(CatalogItem relation)
    {
        var name = Name(_files.GetValueOrDefault(relation.Name, relation.Name));
        if (!_hasSchemas || relation.Schema is not { } schema)
        {
            return new(relation.Kind, name);
        }

        return Has(DialectFeatures.Schemas) ? new(relation.Kind, name, Name(schema)) : new(relation.Kind, $"{Name(schema)}_{name}");
    }

    /// <summary>Writes a name that the target accepts.</summary>
    /// <param name="name">Name in the source.</param>
    /// <returns>The same name, or a similar one that is shorter or without other characters.</returns>
    internal string Name(string name)
    {
        if (_names.TryGetValue(name, out var known))
        {
            return known;
        }

        var similar = Shorten(Has(DialectFeatures.QuotedNames) || SqlName.IsSimple(name) ? name : SqlName.Simple(name, "name"));
        var written = similar;
        for (var number = 2; written != name && !_used.Add(written); number++)
        {
            written = $"{similar}_{number.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
        }

        _names.Add(name, written);
        return written;
    }

    /// <summary>Converts a table.</summary>
    /// <param name="table">Table of the source.</param>
    /// <returns>The table for the target.</returns>
    internal TableModel Convert(TableModel table)
    {
        var item = Name(table.Item);
        if (item.Name != table.Item.Name)
        {
            Notes.Add($"{table.Item.Name} is written as {item.Name}.");
        }

        var columns = new List<ColumnModel>(table.Columns.Count);
        foreach (var column in table.Columns)
        {
            columns.Add(Convert(table, item, column));
        }

        foreach (var trigger in table.Triggers)
        {
            Notes.Add($"{table.Item.Name}: the trigger {trigger.Name} is not written, because its code belongs to the source.");
        }

        var result = new TableModel(item, columns, Keys(table), ForeignKeys(table), Checks(table), []) { Comment = table.Comment };
        return result with { Indexes = Indexes(table, result) };
    }

    /// <summary>Removes the endings of a data file.</summary>
    /// <param name="file">File name.</param>
    /// <returns>The rest of the name.</returns>
    private static string WithoutEnding(string file)
    {
        var name = file;
        while (Path.GetExtension(name) is { Length: > 0 } ending && ending.Length < name.Length && NameList.Contains(FileFormats.Extensions, ending))
        {
            name = Path.GetFileNameWithoutExtension(name);
        }

        return name;
    }

    /// <summary>Joins names in a message.</summary>
    /// <param name="table">Table.</param>
    /// <param name="text">What changes.</param>
    /// <returns>The message.</returns>
    private static string Note(TableModel table, string text) => $"{table.Item.Name}: {text}";

    /// <summary>Reports whether the target supports a feature.</summary>
    /// <param name="feature">Feature.</param>
    /// <returns>Whether it does.</returns>
    private bool Has(DialectFeatures feature) => (_target.Features & feature) != 0;

    /// <summary>Shortens a name that is too long for the target, and leaves space for a number and for the names that the target derives from it.</summary>
    /// <param name="name">Name.</param>
    /// <returns>The name, or its beginning.</returns>
    private string Shorten(string name)
    {
        const int mostBytes = 63;
        const int mostLetters = 64;
        const int space = 12;
        var countsBytes = _target == SqlDialects.PostgreSql;
        var otherLimit = _target == SqlDialects.MySql ? mostLetters : int.MaxValue;
        var limit = countsBytes ? mostBytes : otherLimit;
        var (length, end) = (0, 0);
        foreach (var letter in name.EnumerateRunes())
        {
            length += countsBytes ? letter.Utf8SequenceLength : 1;
            end += length <= limit - space ? letter.Utf16SequenceLength : 0;
        }

        return length <= limit ? name : name[..end];
    }

    /// <summary>Remembers the columns that are compared by keys, references and indexes.</summary>
    /// <param name="table">Table of the source.</param>
    private void AddKeys(TableModel table)
    {
        foreach (var key in table.Keys)
        {
            Add(table.Item, key.Columns);
        }

        foreach (var index in table.Indexes)
        {
            Add(table.Item, index.Parts);
        }

        foreach (var key in table.ForeignKeys)
        {
            Add(table.Item, key.Columns);
            Add(key.Target with { Schema = key.Target.Schema ?? table.Item.Schema }, key.TargetColumns);
        }

        void Add(CatalogItem item, IReadOnlyList<string> columns)
        {
            foreach (var column in columns)
            {
                _ = _keys.Add((item.Schema, item.Name, IndexPart.Parse(column).Expression));
            }
        }
    }

    /// <summary>Converts a column.</summary>
    /// <param name="table">Table of the source.</param>
    /// <param name="item">Table of the target.</param>
    /// <param name="column">Column of the source.</param>
    /// <returns>The column for the target.</returns>
    private ColumnModel Convert(TableModel table, CatalogItem item, ColumnModel column)
    {
        var type = ColumnTypes.Translate(column, _source, _target, _keys.Contains((table.Item.Schema, table.Item.Name, column.Name)), out var problem);
        if (problem is not null)
        {
            Notes.Add(Note(table, problem));
        }

        var result = new ColumnModel(Name(column.Name), type, column.Required) { Comment = Describe(table, column) };
        if (result.Name != column.Name)
        {
            Notes.Add(Note(table, $"the column {column.Name} is written as {result.Name}."));
        }

        if (column.IsIdentity || PortableDefault.IsNumbered(column.Default))
        {
            return Numbered(table, item, column, result);
        }

        if (column.Computed is { Length: > 0 } computed)
        {
            return Computed(table, result, computed);
        }

        if (string.IsNullOrWhiteSpace(column.Default))
        {
            return result;
        }

        var value = _defaults.Write(column.Default, ColumnTypes.ShapeOf(_source, column.Type), type);
        if (value is null && !column.Default.Equals("NULL", StringComparison.OrdinalIgnoreCase))
        {
            Notes.Add(Note(table, $"the default {column.Default} of {column.Name} is not written."));
        }

        return result with { Default = value };
    }

    /// <summary>Keeps the description of a column where the target has such texts. MySQL limits their length.</summary>
    /// <param name="table">Table of the source.</param>
    /// <param name="column">Column of the source.</param>
    /// <returns>The description, or null.</returns>
    private string? Describe(TableModel table, ColumnModel column)
    {
        const int mostLetters = 1024;
        if (!Has(DialectFeatures.Comments) || string.IsNullOrWhiteSpace(column.Comment))
        {
            return null;
        }

        if (_target != SqlDialects.MySql || column.Comment.Length <= mostLetters)
        {
            return column.Comment;
        }

        Notes.Add(Note(table, $"the description of {column.Name} is shortened."));
        return column.Comment[..mostLetters];
    }

    /// <summary>Converts a column that receives its values from a sequence.</summary>
    /// <param name="table">Table of the source.</param>
    /// <param name="item">Table of the target.</param>
    /// <param name="column">Column of the source.</param>
    /// <param name="result">Column of the target.</param>
    /// <returns>The complete column.</returns>
    private ColumnModel Numbered(TableModel table, CatalogItem item, ColumnModel column, ColumnModel result)
    {
        var isKey = table.Keys is [{ Columns: [var only] }, ..] && only == column.Name;
        if (Has(DialectFeatures.Identity))
        {
            if (isKey || (_target != SqlDialects.Sqlite && _target != SqlDialects.MySql))
            {
                return result with { IsIdentity = true };
            }

            Notes.Add(Note(table, $"{column.Name} is not numbered automatically, because only a primary key can be."));
            return result;
        }

        if (!Has(DialectFeatures.Sequences))
        {
            Notes.Add(Note(table, $"{column.Name} is not numbered automatically."));
            return result;
        }

        var sequence = new CatalogItem(CatalogKind.Sequence, $"{item.Name}_{result.Name}_seq");
        Sequences.Add((table, column.Name, sequence));
        return result with { Default = $"nextval('{sequence.Name}')" };
    }

    /// <summary>Converts a computed column.</summary>
    /// <param name="table">Table of the source.</param>
    /// <param name="result">Column of the target.</param>
    /// <param name="computed">Expression of the source.</param>
    /// <returns>The complete column.</returns>
    private ColumnModel Computed(TableModel table, ColumnModel result, string computed)
    {
        var expression = Has(DialectFeatures.ComputedColumns) ? Portable(table, computed) : null;
        if (expression is null)
        {
            Notes.Add(Note(table, $"{result.Name} is an ordinary column and is not computed as {computed}."));
        }

        return result with { Computed = expression };
    }

    /// <summary>Converts an expression.</summary>
    /// <param name="table">Table of the source.</param>
    /// <param name="expression">Expression of the source.</param>
    /// <returns>The expression, or null when it is not portable.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private string? Portable(TableModel table, string expression)
    {
        return PortableSql.Convert(expression, Find, _target == SqlDialects.SqlServer);

        string? Find(string word)
        {
            foreach (var column in table.Columns)
            {
                if (column.Name.Equals(word, StringComparison.OrdinalIgnoreCase))
                {
                    return _target.Column(Name(column.Name));
                }
            }

            return null;
        }
    }

    /// <summary>Converts column names.</summary>
    /// <param name="columns">Names in the source.</param>
    /// <returns>Names in the target.</returns>
    private string[] Names(IReadOnlyList<string> columns)
    {
        var names = new string[columns.Count];
        for (var index = 0; index < names.Length; index++)
        {
            names[index] = Name(columns[index]);
        }

        return names;
    }

    /// <summary>Converts keys. Their names are left to the target, because every source has other rules for them.</summary>
    /// <param name="table">Table of the source.</param>
    /// <returns>Keys of the target.</returns>
    private List<KeyModel> Keys(TableModel table)
    {
        var keys = new List<KeyModel>(table.Keys.Count);
        foreach (var key in table.Keys)
        {
            keys.Add(new(null, key.IsPrimary, Names(key.Columns)));
        }

        return keys;
    }

    /// <summary>Converts references.</summary>
    /// <param name="table">Table of the source.</param>
    /// <returns>References of the target.</returns>
    private List<ForeignKeyModel> ForeignKeys(TableModel table)
    {
        var keys = new List<ForeignKeyModel>(table.ForeignKeys.Count);
        var hasActions = Has(DialectFeatures.ReferenceActions);
        foreach (var key in table.ForeignKeys)
        {
            if (!hasActions && (key.OnDelete ?? key.OnUpdate) is { } action)
            {
                Notes.Add(Note(table, $"the relation to {key.Target.Name} does not have its action {action}."));
            }

            var target = Name(key.Target with { Schema = key.Target.Schema ?? table.Item.Schema });
            keys.Add(new(null, Names(key.Columns), target, Names(key.TargetColumns), hasActions ? key.OnDelete : null, hasActions ? key.OnUpdate : null));
        }

        return keys;
    }

    /// <summary>Converts row conditions.</summary>
    /// <param name="table">Table of the source.</param>
    /// <returns>Conditions of the target.</returns>
    private List<CheckModel> Checks(TableModel table)
    {
        var checks = new List<CheckModel>(table.Checks.Count);
        foreach (var check in table.Checks)
        {
            if (Portable(table, check.Expression) is { } expression)
            {
                checks.Add(new(Has(DialectFeatures.NamedChecks) && check.Name is { } name ? Name(name) : null, expression));
                continue;
            }

            Notes.Add(Note(table, $"the condition {check.Expression} is not written."));
        }

        return checks;
    }

    /// <summary>Converts indexes.</summary>
    /// <param name="table">Table of the source.</param>
    /// <param name="converted">Table of the target with its columns.</param>
    /// <returns>Indexes of the target.</returns>
    private List<IndexModel> Indexes(TableModel table, TableModel converted)
    {
        var indexes = new List<IndexModel>(table.Indexes.Count);
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var column in table.Columns)
        {
            names[column.Name] = Name(column.Name);
        }

        var translation = new IndexTranslation(table, _target, names);
        foreach (var index in table.Indexes)
        {
            if (translation.Convert(index, converted, out var problem) is not { } written)
            {
                Notes.Add(Note(table, $"the index {index.Name} is not written, because {problem}."));
                continue;
            }

            var name = Name(index.Name);
            name = _indexes.Contains(name) ? Name($"{converted.Item.Name}_{name}") : name;
            _ = _indexes.Add(name);
            indexes.Add(written with { Name = name });
        }

        return indexes;
    }
}
