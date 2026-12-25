// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Everything that is needed to write the statements that rename an entry.</summary>
/// <param name="Session">Source.</param>
/// <param name="Item">Entry.</param>
/// <param name="Users">Entries that use it, or null when the source cannot tell.</param>
internal sealed record RenamePlan(IDataSession Session, CatalogItem Item, IReadOnlyList<DependentModel>? Users)
{
    /// <summary>Name of every primary key in MySQL.</summary>
    private const string MySqlKey = "PRIMARY";

    /// <summary>Gets the table or view, or the table that owns the part.</summary>
    internal TableModel? Table { get; private init; }

    /// <summary>Gets the place of the part inside its table, or null for other entries.</summary>
    internal DesignLine? Line { get; private init; }

    /// <summary>Gets the sequence.</summary>
    internal SequenceDetails? Sequence { get; private init; }

    /// <summary>Gets the tables that number their rows with the sequence.</summary>
    internal IReadOnlyList<TableModel> Numbered { get; private init; } = [];

    /// <summary>Gets the function or procedure.</summary>
    internal RoutineDetails? Routine { get; private init; }

    /// <summary>Gets a sentence about what the new name breaks, or an empty text.</summary>
    internal string Warning
    {
        get
        {
            // These sources keep views, references and defaults working when a name changes.
            var follows = Session.Dialect == SqlDialects.PostgreSql || Session.Dialect == SqlDialects.Sqlite;
            var users = DesignEdits.Without(Users ?? [], static user => user.Kind is not (DependencyKind.View or DependencyKind.Routine or DependencyKind.Trigger or DependencyKind.Computed));
            return Users switch
            {
                null => "This source cannot list what uses this entry. Views and functions may need the new name.",
                _ when users.Count == 0 => string.Empty,
                _ when follows => $"Used by {Dependents.List(users)}. Views get the new name on their own. Check the functions.",
                _ => $"Used by {Dependents.List(users)}. They keep the old name and stop working until you change them.",
            };
        }
    }

    /// <summary>Reports whether an entry can get another name.</summary>
    /// <param name="session">Source.</param>
    /// <param name="item">Entry.</param>
    /// <returns>Whether statements for it exist.</returns>
    internal static bool Fits(IDataSession session, CatalogItem item) => item.Kind switch
    {
        CatalogKind.Source or CatalogKind.Database or CatalogKind.Folder or CatalogKind.Operation => false,
        CatalogKind.Schema => session.Dialect == SqlDialects.PostgreSql,
        _ => !item.IsUnnamed && !(item.Kind is CatalogKind.Key && item.Name is MySqlKey),
    };

    /// <summary>Reads what the statements need.</summary>
    /// <param name="session">Source.</param>
    /// <param name="item">Entry.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="ArgumentException">The entry gets its name from somewhere else.</exception>
    internal static async Task<RenamePlan> CreateAsync(IDataSession session, CatalogItem item, CancellationToken cancellationToken)
    {
        var users = await Dependents.FindAsync(session, item, cancellationToken).ConfigureAwait(false);
        var plan = new RenamePlan(session, item, users);
        switch (item.Kind)
        {
            case CatalogKind.Schema:
            {
                return plan;
            }

            case CatalogKind.Routine:
            {
                return plan with { Routine = await session.Catalog!.RoutineAsync(item, cancellationToken).ConfigureAwait(false) };
            }

            case CatalogKind.Sequence:
            {
                var tables = new List<TableModel>();
                foreach (var user in session.Dialect == SqlDialects.Native ? users ?? [] : [])
                {
                    if (user is { Kind: DependencyKind.Default, Item.Owner: { } name } && !tables.Exists(table => DesignEdits.IsSame(user.Item with { Name = name }, table)))
                    {
                        tables.Add(await session.DescribeAsync(new(CatalogKind.Table, name, user.Item.Schema, null, item.Database), cancellationToken).ConfigureAwait(false));
                    }
                }

                return plan with { Sequence = await session.Catalog!.SequenceAsync(item, cancellationToken).ConfigureAwait(false), Numbered = tables };
            }

            default:
            {
                var relation = item.Owner is { } owner ? new CatalogItem(CatalogKind.Table, owner, item.Schema, null, item.Database) : item;
                var table = await session.DescribeAsync(relation, cancellationToken).ConfigureAwait(false);
                return plan with { Table = table, Line = item.Owner is null ? null : PartEdits.Locate(table, item) };
            }
        }
    }

    /// <summary>Writes the statements.</summary>
    /// <param name="name">New name.</param>
    /// <returns>Ordered steps, or an empty list when the name stays.</returns>
    /// <exception cref="ArgumentException">The name cannot be used.</exception>
    internal IReadOnlyList<DesignStep> Write(string name)
    {
        var dialect = Session.Dialect;
        var after = Item with { Name = name.Trim() };
        if (after.Name == Item.Name)
        {
            return [];
        }

        _ = dialect.Declared(after.Name);
        var stored = new SchemaObject(Item);
        return this switch
        {
            { Sequence: { } sequence } => Renumber(sequence, after),
            { Routine: { } routine } => Rename(routine, after),
            { Table: { } table } when Item.IsRelation => dialect.Alter(table, Move(table, after.Name)),
            { Table: { } table, Line: { } line } => DesignSteps.Write(dialect, table, PartEdits.Rename(dialect, table, line, after.Name), []),
            _ => dialect.Alter(stored, new(after)),
        };
    }

    /// <summary>Changes the name of a table together with its references to itself.</summary>
    /// <param name="table">Table.</param>
    /// <param name="name">New name.</param>
    /// <returns>The changed table.</returns>
    private static TableModel Move(TableModel table, string name)
    {
        var item = table.Item with { Name = name };
        return table with { Item = item, ForeignKeys = SqlList.Map(table.ForeignKeys, key => DesignEdits.IsSame(key.Target, table) ? key with { Target = item } : key) };
    }

    /// <summary>Renames a sequence. ReactiveDB creates it again, so the tables have to use the new one first.</summary>
    /// <param name="sequence">Sequence.</param>
    /// <param name="after">New name.</param>
    /// <returns>Ordered steps.</returns>
    private IReadOnlyList<DesignStep> Renumber(SequenceDetails sequence, CatalogItem after)
    {
        var dialect = Session.Dialect;
        if (dialect != SqlDialects.Native)
        {
            return SequenceSteps.Change(dialect, sequence, after, SequenceSteps.Read(sequence), SequenceSteps.Next(sequence));
        }

        var created = new SchemaObject(after) { Sequence = SequenceSteps.Read(sequence) with { Start = SequenceSteps.Next(sequence) } };
        var steps = new List<DesignStep>(dialect.Create(created));
        foreach (var table in Numbered)
        {
            var next = $"{DesignEdits.NextValue}'{Item.Name}')";
            var renamed = $"{DesignEdits.NextValue}'{after.Name}')";
            var columns = SqlList.Map(table.Columns, column => next.Equals(column.Default, StringComparison.OrdinalIgnoreCase) ? column with { Default = renamed } : column);
            steps.AddRange(dialect.Alter(table, table with { Columns = columns }));
        }

        steps.Add(dialect.Drop(sequence.Item) with { Summary = $"Delete the old sequence {Item.Name}", LosesData = false });
        return steps;
    }

    /// <summary>Renames a function or procedure.</summary>
    /// <param name="routine">Function or procedure.</param>
    /// <param name="after">New name.</param>
    /// <returns>Ordered steps.</returns>
    /// <exception cref="ArgumentException">The source does not show the text of the function.</exception>
    private IReadOnlyList<DesignStep> Rename(RoutineDetails routine, CatalogItem after)
    {
        var dialect = Session.Dialect;
        if (dialect == SqlDialects.PostgreSql)
        {
            var arguments = Item.Arguments is { } text ? $"({text})" : string.Empty;
            return [new($"ALTER ROUTINE {dialect.Relation(Item)}{arguments} RENAME TO {dialect.Column(after.Name)}", DesignText.Rename(Item, after))];
        }

        if (dialect == SqlDialects.Native)
        {
            var model = RoutineText.Read(routine) ?? throw new ArgumentException($"{Item.Name} has several forms. Create it again with its new name in the editor.");
            var function = new SchemaObject(Item) { Routine = model };
            return dialect.Alter(function, function with { Item = after });
        }

        var definition = routine.Definition ?? throw new ArgumentException($"The server does not show the text of {Item.Name}, so it cannot be created again with another name.");
        var stored = new SchemaObject(Item) { Definition = definition };
        return dialect.Alter(stored, new(after) { Definition = StatementName.Replace(definition, dialect.Column(after.Name)) });
    }
}
