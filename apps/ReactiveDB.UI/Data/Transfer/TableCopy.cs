// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;
using ReactiveDB.UI.Data.Model;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Creates the definition of a table in one source from a table of another.</summary>
internal static class TableCopy
{
    /// <summary>Reports whether two sources use the same SQL, so that types, defaults and checks can be used as they are.</summary>
    /// <param name="source">Source of the rows, or null.</param>
    /// <param name="target">Destination.</param>
    /// <returns>Whether the adapters are the same.</returns>
    internal static bool AreSame(IDataSession? source, IDataSession target) => (source, target) switch
    {
        (NativeSession, NativeSession) => true,
        (ProviderSession left, ProviderSession right) => left.Provider == right.Provider,
        _ => false,
    };

    /// <summary>Reports whether two sources are the same database, also when the user connected to it twice.</summary>
    /// <param name="source">Source of the rows.</param>
    /// <param name="target">Destination.</param>
    /// <returns>Whether a change of the destination changes the source too.</returns>
    internal static bool IsSameDatabase(IDataSession source, IDataSession target) => ReferenceEquals(source, target)
        || (source is ProviderSession && AreSame(source, target) && source.Location == target.Location);

    /// <summary>Finds the columns of keys and indexes.</summary>
    /// <param name="table">Table, or null.</param>
    /// <returns>Names.</returns>
    internal static HashSet<string> Keyed(TableModel? table)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var key in table?.Keys ?? [])
        {
            names.UnionWith(key.Columns);
        }

        foreach (var index in table?.Indexes ?? [])
        {
            names.UnionWith(index.Parts);
        }

        return names;
    }

    /// <summary>Writes the statements that create a table for rows of another source.</summary>
    /// <param name="provider">Adapter of the destination, or null for ReactiveDB.</param>
    /// <param name="table">Definition.</param>
    /// <returns>Statements. The first one creates the table.</returns>
    internal static DesignStep[] Create(ProviderDialect? provider, TableModel table)
    {
        DesignStep[] steps = [.. TypeMap.Dialect(provider).Create(table)];

        // A server can still default to an encoding that rejects some of the copied text.
        steps[0] = steps[0] with { Sql = steps[0].Sql + provider?.TableOptions };
        return steps;
    }

    /// <summary>Removes a table that a stopped copy created.</summary>
    /// <param name="session">Destination.</param>
    /// <param name="item">Table.</param>
    /// <returns>Whether the table is gone. The failure that stopped the copy says more than a second one.</returns>
    internal static async Task<bool> TryRemoveAsync(IDataSession session, CatalogItem item)
    {
        try
        {
            _ = await session.ExecuteAsync(session.Dialect.Script([session.Dialect.Drop(item)]), CancellationToken.None).ConfigureAwait(false);
            return true;
        }
        catch (Exception error) when (error is DbException or InvalidOperationException or IOException or TimeoutException)
        {
            _ = error;
            return false;
        }
    }

    /// <summary>Writes statements that remove the rows of tables. Either all of them take effect or none.</summary>
    /// <param name="dialect">Rules of the source.</param>
    /// <param name="tables">Tables, starting with the ones that refer to others.</param>
    /// <returns>Statements.</returns>
    internal static IReadOnlyList<DesignStep> Empty(ISqlDialect dialect, List<TableModel> tables)
    {
        var steps = tables.ConvertAll(table => new DesignStep($"DELETE FROM {dialect.Relation(table.Item)}", $"Delete all rows of {table.Item.Name}", LosesData: true));

        // A script of schema changes has no transaction on MySQL, but rows can be restored there.
        return (dialect.Features & DialectFeatures.TransactionalDesign) != 0 ? steps : [new("START TRANSACTION", "Start"), .. steps, new("COMMIT", "Finish")];
    }

    /// <summary>Creates the definition of a table for rows, with the keys and plain indexes of their source.</summary>
    /// <param name="rows">Rows with their columns.</param>
    /// <param name="item">Name and place of the new table.</param>
    /// <param name="provider">Relational adapter of the destination, or null for ReactiveDB.</param>
    /// <param name="indexNames">Names of the indexes that the destination has.</param>
    /// <returns>Definition.</returns>
    internal static TableModel Model(TransferRows rows, CatalogItem item, ProviderDialect? provider, IndexNames indexNames)
    {
        var keyed = Keyed(rows.Table);
        var targets = ImportMapping.Names(rows.Columns, provider, rows.Table is not null);
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        var columns = new ColumnModel[targets.Length];
        for (var index = 0; index < columns.Length; index++)
        {
            var column = rows.Columns[index];
            names[column.Name] = targets[index];
            columns[index] = new(targets[index], TypeMap.For(column.Format, provider, keyed.Contains(column.Name)), rows.Table?.Column(column.Name) is { Required: true });
        }

        if (rows.Table is not { } table)
        {
            return new(item, columns, [], [], [], []);
        }

        var model = new TableModel(item, columns, Keys(table, Primary(table, names), names), [], [], []);
        return model with { Indexes = Indexes(table, model, new(table, TypeMap.Dialect(provider), names), false, indexNames, []) };
    }

    /// <summary>Creates the definition of a new table with the keys, indexes and constraints of its source.</summary>
    /// <param name="plan">Copy into a new table.</param>
    /// <param name="resolve">Finds the copy of a referenced table, or returns null when a reference must be left out.</param>
    /// <param name="indexNames">Names of the indexes that the destination has.</param>
    /// <param name="notes">Receives explanations of what was left out.</param>
    /// <returns>Definition, or null when the source has no definition.</returns>
    internal static TableModel? Definition(ImportPlan plan, Func<CatalogItem, CatalogItem?> resolve, IndexNames indexNames, ICollection<string> notes)
    {
        if (plan.Rows.Table is not { } source)
        {
            return null;
        }

        if (ReferenceEquals(plan.Rows.Origin, plan.Session))
        {
            indexNames.Reserve(source);
        }

        var included = plan.Included;
        var isSame = AreSame(plan.Rows.Origin, plan.Session);
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var column in included)
        {
            names[column.Source] = column.Name;
        }

        var definition = new TableModel(
            plan.Item,
            Columns(plan, source, isSame, notes),
            Keys(source, plan.Key, names),
            References(source, names, resolve, notes),
            isSame && included.Length == source.Columns.Count && AreUnchanged(included) ? source.Checks : [],
            []);
        definition = definition with { Indexes = Indexes(source, definition, new(source, plan.Session.Dialect, names), isSame, indexNames, notes) };
        if (definition.Checks.Count != source.Checks.Count)
        {
            notes.Add($"{source.Item.Name}: the check constraints were left out, because their SQL can differ.");
        }

        return definition;
    }

    /// <summary>Finds the columns of the primary key when all of them are copied.</summary>
    /// <param name="table">Copied table.</param>
    /// <param name="names">New names by the names in the source.</param>
    /// <returns>New names, or nothing.</returns>
    private static string[] Primary(TableModel table, Dictionary<string, string> names)
    {
        foreach (var key in table.Keys)
        {
            if (key.IsPrimary)
            {
                return Rename(key.Columns, names) ?? [];
            }
        }

        return [];
    }

    /// <summary>Reports whether every column keeps its name.</summary>
    /// <param name="columns">Columns.</param>
    /// <returns>Whether expressions with the names stay valid.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool AreUnchanged(ImportColumn[] columns) => Array.TrueForAll(columns, static column => column.Name == column.Source);

    /// <summary>Describes the columns. Computed columns become ordinary ones, because their values are copied.</summary>
    /// <param name="plan">Copy into a new table.</param>
    /// <param name="source">Copied table.</param>
    /// <param name="isSame">Whether defaults can be used as they are.</param>
    /// <param name="notes">Receives explanations.</param>
    /// <returns>Columns.</returns>
    private static ColumnModel[] Columns(ImportPlan plan, TableModel source, bool isSame, ICollection<string> notes)
    {
        var (included, key, provider) = (plan.Included, plan.Key, TransferSource.ProviderOf(plan.Session));
        var columns = new ColumnModel[included.Length];
        var lost = new List<string>();
        for (var index = 0; index < columns.Length; index++)
        {
            var column = included[index];
            var known = source.Column(column.Source);
            var isNumbered = ColumnDefaults.IsNumbered(known);
            var created = new ColumnModel(column.Name, column.Type, column.IsKey || known is { Required: true }, null, isNumbered && ColumnDefaults.CanNumber(key, column, provider));
            columns[index] = isNumbered ? created : created with { Default = Default(column.Type, known, isSame, provider) };
            if (columns[index] is { IsIdentity: false, Default: null } && (isNumbered || known?.Default is not null))
            {
                lost.Add(column.Name);
            }
        }

        if (lost.Count != 0)
        {
            notes.Add($"{source.Item.Name}: the default values of {string.Join(", ", lost)} were left out, because their SQL can differ.");
        }

        return columns;
    }

    /// <summary>Selects the default of a new column. A default can contain a type that only the source has.</summary>
    /// <param name="type">Type of the new column.</param>
    /// <param name="known">Column of the source, or null when it is not a column of a table.</param>
    /// <param name="isSame">Whether defaults can be used as they are.</param>
    /// <param name="provider">Relational adapter of the destination, or null for ReactiveDB.</param>
    /// <returns>Default, or null.</returns>
    private static string? Default(string type, ColumnModel? known, bool isSame, ProviderDialect? provider) =>
        isSame && type == known?.Type ? known.Default : ColumnDefaults.Portable(known?.Default, type, provider);

    /// <summary>Selects the primary key and the unique constraints whose columns are all copied.</summary>
    /// <param name="source">Copied table.</param>
    /// <param name="primary">Columns of the primary key.</param>
    /// <param name="names">New names by the names in the source.</param>
    /// <returns>Keys.</returns>
    private static List<KeyModel> Keys(TableModel source, string[] primary, Dictionary<string, string> names)
    {
        var keys = new List<KeyModel>();
        if (primary.Length != 0)
        {
            keys.Add(new(null, true, primary));
        }

        foreach (var key in source.Keys)
        {
            if (!key.IsPrimary && Rename(key.Columns, names) is { } columns && !columns.AsSpan().SequenceEqual(primary))
            {
                keys.Add(new(null, false, columns));
            }
        }

        return keys;
    }

    /// <summary>Selects the references to tables that exist in the destination.</summary>
    /// <param name="source">Copied table.</param>
    /// <param name="names">New names by the names in the source.</param>
    /// <param name="resolve">Finds the copy of a referenced table.</param>
    /// <param name="notes">Receives explanations.</param>
    /// <returns>References.</returns>
    private static List<ForeignKeyModel> References(TableModel source, Dictionary<string, string> names, Func<CatalogItem, CatalogItem?> resolve, ICollection<string> notes)
    {
        var references = new List<ForeignKeyModel>();
        foreach (var reference in source.ForeignKeys)
        {
            if (Rename(reference.Columns, names) is { } columns && resolve(reference.Target) is { } target)
            {
                references.Add(reference with { Name = null, Columns = columns, Target = target });
            }
            else
            {
                notes.Add($"{source.Item.Name}: the reference to {reference.Target.Name} was left out.");
            }
        }

        return references;
    }

    /// <summary>Reports whether a copy has every column with its name.</summary>
    /// <param name="source">Copied table.</param>
    /// <param name="table">New table with its columns.</param>
    /// <returns>Whether nothing changes.</returns>
    private static bool IsWhole(TableModel source, TableModel table)
    {
        if (source.Columns.Count != table.Columns.Count)
        {
            return false;
        }

        for (var index = 0; index < source.Columns.Count; index++)
        {
            if (source.Columns[index].Name != table.Columns[index].Name)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Selects the indexes that the destination can have.</summary>
    /// <param name="source">Copied table.</param>
    /// <param name="table">New table with its columns.</param>
    /// <param name="translation">Writes the indexes for the new table.</param>
    /// <param name="isSame">Whether methods, expressions and conditions can be used as they are.</param>
    /// <param name="indexNames">Names of the indexes that the destination has.</param>
    /// <param name="notes">Receives explanations.</param>
    /// <returns>Indexes.</returns>
    private static List<IndexModel> Indexes(
        TableModel source,
        TableModel table,
        IndexTranslation translation,
        bool isSame,
        IndexNames indexNames,
        ICollection<string> notes)
    {
        var isWhole = isSame && IsWhole(source, table);
        var indexes = new List<IndexModel>();
        foreach (var index in source.Indexes)
        {
            string problem;
            if ((isSame ? translation.Move(index, out problem) : translation.Convert(index, table, out problem)) is not { } copy)
            {
                notes.Add($"{source.Item.Name}: the index {index.Name} was left out, because {problem}.");
                continue;
            }

            // The statement knows the order and the additional columns, which stay when all columns are copied.
            indexes.Add(copy with { Name = indexNames.Choose(index.Name, table.Item.Name, copy.Parts), Definition = isWhole ? index.Definition : null });
        }

        return indexes;
    }

    /// <summary>Changes the names of columns.</summary>
    /// <param name="columns">Names in the source.</param>
    /// <param name="names">New names by the names in the source.</param>
    /// <returns>New names, or null when a column is not copied.</returns>
    private static string[]? Rename(IReadOnlyList<string> columns, Dictionary<string, string> names)
    {
        var renamed = new string[columns.Count];
        for (var index = 0; index < renamed.Length; index++)
        {
            if (!names.TryGetValue(columns[index], out var name))
            {
                return null;
            }

            renamed[index] = name;
        }

        return renamed;
    }
}
