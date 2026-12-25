// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Finds what has to change in one structure to match another one, and writes the script.</summary>
internal sealed class StructureComparison
{
    /// <summary>Missing schemas of the target.</summary>
    private readonly List<string> _schemas = [];

    /// <summary>Initializes a new instance of the <see cref="StructureComparison"/> class.</summary>
    /// <param name="source">Structure to match.</param>
    /// <param name="target">Structure to change.</param>
    /// <param name="differences">Tables and views.</param>
    private StructureComparison(CompareSide source, CompareSide target, IReadOnlyList<StructureDifference> differences)
    {
        Source = source;
        Target = target;
        Differences = differences;
    }

    /// <summary>Gets the structure to match.</summary>
    internal CompareSide Source { get; }

    /// <summary>Gets the structure to change.</summary>
    internal CompareSide Target { get; }

    /// <summary>Gets the tables and views of both, sorted by name.</summary>
    internal IReadOnlyList<StructureDifference> Differences { get; }

    /// <summary>Gets a remark about what is not compared, or an empty text.</summary>
    internal string Note { get; private init; } = string.Empty;

    /// <summary>Compares two structures.</summary>
    /// <param name="source">Structure to match.</param>
    /// <param name="target">Structure to change.</param>
    /// <param name="progress">Receives the progress, or null.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The comparison.</returns>
    internal static async Task<StructureComparison> ReadAsync(CompareSide source, CompareSide target, IProgress<WorkProgress>? progress, CancellationToken cancellationToken)
    {
        var home = (Source: await source.HomeAsync(cancellationToken).ConfigureAwait(false), Target: await target.HomeAsync(cancellationToken).ConfigureAwait(false));
        (source, target) = (Narrow(source, target, home.Source), Narrow(target, source, home.Target));
        var wanted = await source.ReadAsync(progress, cancellationToken).ConfigureAwait(false);
        var stored = await target.ReadAsync(progress, cancellationToken).ConfigureAwait(false);
        var translation = new StructureTranslation(source.Session.Dialect, target.Session.Dialect, home, target.Scope?.Database, wanted);
        var isTable = source.IsTable && target.IsTable;
        var views = 0;
        if (!translation.IsSameEngine)
        {
            var count = wanted.Count + stored.Count;
            (wanted, stored) = (WithoutViews(wanted), WithoutViews(stored));
            views = count - wanted.Count - stored.Count;
        }

        var counterparts = new Counterparts(stored);
        var differences = new List<StructureDifference>(wanted.Count);
        foreach (var table in wanted)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var match = isTable ? stored[0] : counterparts.Take(translation.Place(table.Item));
            differences.Add(StructureDifference.Create(translation, target.Session.Dialect, table, match));
        }

        foreach (var table in isTable ? [] : counterparts.Remaining)
        {
            differences.Add(StructureDifference.CreateExtra(table));
        }

        FollowTypes(target.Session.Dialect, differences);
        MarkLocked(target, differences);
        differences.Sort(static (left, right) => string.Compare(left.Item.Name, right.Item.Name, StringComparison.OrdinalIgnoreCase));
        var comparison = new StructureComparison(source, target, differences) { Note = Describe(translation.IsSameEngine, isTable, views) };
        await comparison.FindSchemasAsync(cancellationToken).ConfigureAwait(false);
        return comparison;
    }

    /// <summary>Writes the steps that remove differences.</summary>
    /// <param name="chosen">Differences.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>Ordered steps.</returns>
    /// <exception cref="InputException">The source cannot make one of the changes.</exception>
    internal async Task<IReadOnlyList<DesignStep>> WriteAsync(IReadOnlyList<StructureDifference> chosen, CancellationToken cancellationToken)
    {
        var dialect = Target.Session.Dialect;
        var sequences = await SequencesAsync(cancellationToken).ConfigureAwait(false);
        var steps = new List<DesignStep>();
        foreach (var schema in Needed(chosen))
        {
            steps.AddRange(dialect.Create(new SchemaObject(new(CatalogKind.Schema, schema, schema, null, Target.Scope?.Database))));
        }

        var removedViews = new MigrationOrder(Choose(chosen, isView: true, isExtra: true)).SortViews();
        removedViews.Reverse();
        AddRemoved(steps, dialect, removedViews);
        var changed = Choose(chosen, isView: false, isExtra: false);

        // SQLite can refer to a table that is created later, and adding a reference afterwards would copy the table.
        var (tables, later) = dialect == SqlDialects.Sqlite ? (changed, []) : new MigrationOrder(changed).Sort();
        var done = new Dictionary<(string? Schema, string Name), StructureDifference>();
        foreach (var table in tables)
        {
            var stored = table.Stored is null ? null : await Target.Session.DescribeAsync(table.Item, cancellationToken).ConfigureAwait(false);
            Add(steps, table.Item, () =>
            {
                var written = Write(dialect, stored, table.Wanted!, sequences, item => done.GetValueOrDefault((item.Schema, item.Name)));
                return stored is null ? written : Named(written, table.Item);
            });
            done[(table.Item.Schema, table.Item.Name)] = table;
        }

        foreach (var (before, after) in later)
        {
            Add(steps, after.Item, () => Named(dialect.Alter(before, after), after.Item));
        }

        foreach (var view in new MigrationOrder(Choose(chosen, isView: true, isExtra: false)).SortViews())
        {
            Add(steps, view.Item, () => view.Stored is null ? dialect.Create(view.Wanted!) : dialect.Alter(view.Stored, view.Wanted!));
        }

        AddRemoved(steps, dialect, new MigrationOrder(Choose(chosen, isView: false, isExtra: true)).SortRemoved());
        return steps;
    }

    /// <summary>Leaves out views, whose queries belong to one engine.</summary>
    /// <param name="tables">Tables and views.</param>
    /// <returns>The tables.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static List<TableModel> WithoutViews(IReadOnlyList<TableModel> tables) => DesignEdits.Without(tables, static table => table.Item.Kind is CatalogKind.View);

    /// <summary>Limits a whole database to its main schema when it is compared with one schema.</summary>
    /// <param name="side">Structure.</param>
    /// <param name="other">Other structure.</param>
    /// <param name="home">Main schema, or null.</param>
    /// <returns>The structure.</returns>
    private static CompareSide Narrow(CompareSide side, CompareSide other, string? home) => side.HasSchemas && !other.HasSchemas && home is not null
        ? side with { Scope = new(CatalogKind.Schema, home, home, null, side.Scope?.Database) }
        : side;

    /// <summary>Describes what is not compared.</summary>
    /// <param name="isSameEngine">Whether both use the same engine.</param>
    /// <param name="isTable">Whether two tables are compared.</param>
    /// <param name="views">Views that were left out.</param>
    /// <returns>The remark, or an empty text.</returns>
    private static string Describe(bool isSameEngine, bool isTable, int views)
    {
        if (isSameEngine)
        {
            return isTable ? string.Empty : "Tables and views are compared. Sequences and functions are not.";
        }

        var left = views == 0 ? "Triggers" : $"Triggers and {Counts.Of(views, "view")}";
        return $"The two sources use different kinds of databases, so types are translated. {left} are not compared.";
    }

    /// <summary>Compares tables again that cannot change alone, because a column refers to one whose type changes in another table.</summary>
    /// <param name="dialect">Rules of the target.</param>
    /// <param name="differences">Differences.</param>
    private static void FollowTypes(ISqlDialect dialect, List<StructureDifference> differences)
    {
        var known = new Dictionary<(string? Schema, string Name), StructureDifference>();
        foreach (var difference in differences)
        {
            known[(difference.Item.Schema, difference.Item.Name)] = difference;
        }

        for (var index = 0; index < differences.Count; index++)
        {
            if (differences[index] is not { Problem.Length: > 0, Stored: not null, Wanted: not null })
            {
                continue;
            }

            differences[index] = differences[index].Follow(dialect, item => known.GetValueOrDefault((item.Schema, item.Name)));
        }
    }

    /// <summary>Explains which tables cannot be changed although the others can.</summary>
    /// <param name="target">Structure to change.</param>
    /// <param name="differences">Differences.</param>
    private static void MarkLocked(CompareSide target, List<StructureDifference> differences)
    {
        if (target.Reason is not null)
        {
            return;
        }

        for (var index = 0; index < differences.Count; index++)
        {
            if (differences[index].Stored is { } stored && DesignAccess.Reason(target.Session, stored.Item) is { } reason)
            {
                differences[index] = differences[index] with { Problem = reason };
            }
        }
    }

    /// <summary>Selects tables or views.</summary>
    /// <param name="chosen">Differences.</param>
    /// <param name="isView">Whether views are selected.</param>
    /// <param name="isExtra">Whether entries that only the target has are selected.</param>
    /// <returns>The differences.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static List<StructureDifference> Choose(IReadOnlyList<StructureDifference> chosen, bool isView, bool isExtra) =>
        DesignEdits.Without(chosen, difference => !difference.CanChange || difference.IsView != isView || difference.Kind is DifferenceKind.Extra != isExtra);

    /// <summary>Adds the steps that remove entries.</summary>
    /// <param name="steps">Destination.</param>
    /// <param name="dialect">Rules of the target.</param>
    /// <param name="removed">Entries.</param>
    private static void AddRemoved(List<DesignStep> steps, ISqlDialect dialect, List<StructureDifference> removed)
    {
        foreach (var difference in removed)
        {
            Add(steps, difference.Item, () => [dialect.Drop(difference.Item)]);
        }
    }

    /// <summary>Writes the steps of one table. When it cannot change alone, the tables before it have already given it their types.</summary>
    /// <param name="dialect">Rules of the target.</param>
    /// <param name="stored">Stored definition, or null for a new table.</param>
    /// <param name="wanted">Requested definition.</param>
    /// <param name="sequences">Existing sequences.</param>
    /// <param name="find">Finds a table that has changed before.</param>
    /// <returns>Ordered steps.</returns>
    private static IReadOnlyList<DesignStep> Write(
        ISqlDialect dialect,
        TableModel? stored,
        TableModel wanted,
        IReadOnlyList<string> sequences,
        Func<CatalogItem, StructureDifference?> find)
    {
        try
        {
            return DesignSteps.Write(dialect, stored, wanted, sequences);
        }
        catch (ArgumentException) when (stored?.ForeignKeys.Count > 0)
        {
            return DesignSteps.Write(dialect, new FollowedTypes(stored, wanted, find).Apply(), wanted, sequences);
        }
    }

    /// <summary>Puts the name of the table before its steps, because a script can change many tables.</summary>
    /// <param name="steps">Steps.</param>
    /// <param name="item">Table.</param>
    /// <returns>The steps.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static DesignStep[] Named(IReadOnlyList<DesignStep> steps, CatalogItem item) => SqlList.Map(steps, step => step with { Summary = $"{item.Name}: {step.Summary}" });

    /// <summary>Adds the steps of one table, and names it when they cannot be written.</summary>
    /// <param name="steps">Destination.</param>
    /// <param name="item">Table or view.</param>
    /// <param name="write">Writes the steps.</param>
    /// <exception cref="InputException">The source cannot make the change.</exception>
    private static void Add(List<DesignStep> steps, CatalogItem item, Func<IReadOnlyList<DesignStep>> write)
    {
        try
        {
            steps.AddRange(write());
        }
        catch (ArgumentException error)
        {
            throw new InputException($"{item.Name}: {ErrorText.For(error)}", error);
        }
    }

    /// <summary>Lists the missing schemas that chosen tables need.</summary>
    /// <param name="chosen">Differences.</param>
    /// <returns>The names.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private List<string> Needed(IReadOnlyList<StructureDifference> chosen) =>
        DesignEdits.Without(_schemas, schema => DesignEdits.IndexOf(chosen, difference => difference.Item.Schema == schema && difference.CanChange) < 0);

    /// <summary>Finds the schemas that the target does not have.</summary>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>Completion of the search.</returns>
    private async Task FindSchemasAsync(CancellationToken cancellationToken)
    {
        if (!Target.HasSchemas)
        {
            return;
        }

        var known = DesignCatalog.Names(await DesignCatalog.SchemasAsync(Target.Session, Target.Scope?.Database, cancellationToken).ConfigureAwait(false));
        foreach (var difference in Differences)
        {
            if (difference is { Kind: DifferenceKind.Missing, Item.Schema: { } schema } && !SqlList.Contains(known, schema) && !_schemas.Contains(schema))
            {
                _schemas.Add(schema);
            }
        }
    }

    /// <summary>Lists the sequences of a source that numbers rows with them.</summary>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The names.</returns>
    private async Task<IReadOnlyList<string>> SequencesAsync(CancellationToken cancellationToken)
    {
        var session = Target.Session;
        if ((session.Dialect.Features & (DialectFeatures.Identity | DialectFeatures.Sequences)) != DialectFeatures.Sequences)
        {
            return [];
        }

        var main = new CatalogItem(CatalogKind.Schema, NativeReader.MainSchema, NativeReader.MainSchema, null, Target.Scope?.Database);
        return DesignCatalog.Names(await DesignCatalog.ProgramsAsync(session, main, CatalogKind.Sequence, cancellationToken).ConfigureAwait(false));
    }
}
