// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Copies several tables in the order of their references. A failure removes the tables that the copy created.</summary>
/// <param name="plan">What is copied.</param>
/// <param name="progress">Receives the progress.</param>
internal sealed class CopyRun(CopyPlan plan, IProgress<WorkProgress> progress)
{
    /// <summary>What the user can do when a row does not fit.</summary>
    private const string Advice = "Leave out rows that do not fit, or copy this table alone with \"Copy to…\" to choose other types.";

    /// <summary>Remarks for the user.</summary>
    private readonly List<string> _notes = [];

    /// <summary>First problems.</summary>
    private readonly List<string> _problems = [];

    /// <summary>Created tables, latest first.</summary>
    private readonly Stack<CatalogItem> _created = [];

    /// <summary>Copies of the tables by the entry in the source.</summary>
    private readonly Dictionary<(string? Schema, string Name), CatalogItem> _copies = [];

    /// <summary>Names of the copies.</summary>
    private readonly Dictionary<CatalogItem, string> _names = [];

    /// <summary>Existing tables that received rows.</summary>
    private readonly List<string> _changed = [];

    /// <summary>Existing tables whose rows were removed and that did not receive new ones yet.</summary>
    private readonly List<string> _emptied = [];

    /// <summary>Tables of the destination by name.</summary>
    private readonly OrderedDictionary<string, CatalogItem> _existing = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Names of the created indexes.</summary>
    private IndexNames _indexNames = new(true);

    /// <summary>Copied rows.</summary>
    private long _rows;

    /// <summary>Rows that were left out.</summary>
    private long _rejected;

    /// <summary>Copies the tables.</summary>
    /// <param name="plan">What is copied.</param>
    /// <param name="progress">Receives the progress.</param>
    /// <param name="cancellationToken">Undoes the copy of new tables.</param>
    /// <returns>Outcome.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task<CopyResult> RunAsync(CopyPlan plan, IProgress<WorkProgress> progress, CancellationToken cancellationToken) => new CopyRun(plan, progress).RunAsync(cancellationToken);

    /// <summary>Refuses a copy that would meet existing tables although nothing must be changed, or that would copy a table onto itself.</summary>
    /// <param name="plan">What is copied.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Completion of the check.</returns>
    /// <exception cref="InputException">A table exists.</exception>
    internal static async Task CheckAsync(CopyPlan plan, CancellationToken cancellationToken)
    {
        if (plan.Existing is ExistingTables.Stop && await FindExistingAsync(plan, cancellationToken).ConfigureAwait(false) is [var name, ..])
        {
            throw new InputException($"'{name}' already exists in {plan.Target.Name}. Choose what happens to existing tables, or another schema.");
        }

        if (plan.Existing is ExistingTables.Stop or ExistingTables.Skip || !TableCopy.IsSameDatabase(plan.Source, plan.Target))
        {
            return;
        }

        if (Array.Find([.. plan.Items], item => item.Kind is CatalogKind.Table && RelationList.IsIn(plan.Target, item, plan.Schema)) is { } itself)
        {
            throw new InputException($"'{itself.Name}' cannot be copied onto itself. Choose another destination or schema.");
        }
    }

    /// <summary>Lists the copied tables that the destination already has.</summary>
    /// <param name="plan">What is copied.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Names in the destination.</returns>
    internal static async Task<List<string>> FindExistingAsync(CopyPlan plan, CancellationToken cancellationToken)
    {
        var run = new CopyRun(plan, new Progress<WorkProgress>());
        run.ChooseNames();
        await run.ReadExistingAsync(cancellationToken).ConfigureAwait(false);
        var names = new List<string>();
        foreach (var item in plan.Items)
        {
            if (run._existing.TryGetValue(run._names[item], out var existing))
            {
                names.Add(existing.Name);
            }
        }

        return names;
    }

    /// <summary>Copies the tables.</summary>
    /// <param name="cancellationToken">Undoes the copy of new tables.</param>
    /// <returns>Outcome.</returns>
    /// <exception cref="InputException">A table exists.</exception>
    private async Task<CopyResult> RunAsync(CancellationToken cancellationToken)
    {
        progress.Report(new("Reading the definitions"));
        ChooseNames();
        await CheckAsync(plan, cancellationToken).ConfigureAwait(false);
        await ReadExistingAsync(cancellationToken).ConfigureAwait(false);
        _indexNames = new(_existing.Count != 0 || ReferenceEquals(plan.Source, plan.Target));
        var tables = await DescribeAsync(cancellationToken).ConfigureAwait(false);
        await EmptyAsync(tables, cancellationToken).ConfigureAwait(false);
        var copied = 0;
        var index = 0;
        try
        {
            for (; index < tables.Count; index++)
            {
                var part = new PartProgress(progress, tables[index].Name, index, tables.Count);
                copied += await CopyAsync(tables[index].Name, tables[index].Rows, part, cancellationToken).ConfigureAwait(false) ? 1 : 0;
            }
        }
        catch (Exception error)
        {
            var remains = Remains(await RemoveAsync().ConfigureAwait(false));
            if (error is OperationCanceledException && remains.Length == 0)
            {
                throw;
            }

            throw new InputException($"{(error is OperationCanceledException ? string.Empty : $"{tables[index].Name}: ")}{ErrorText.For(error)}{remains}", error);
        }

        return new(copied, _rows, _rejected, _problems, _notes);
    }

    /// <summary>Gives every table its own name in the destination, because tables of different schemas can have the same one.</summary>
    private void ChooseNames()
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var provider = TransferSource.ProviderOf(plan.Target);
        foreach (var item in plan.Items)
        {
            var wanted = ImportMapping.Name(item.Name, provider);
            var name = UniqueNames.Add(used, wanted);
            _names[item] = name;
            if (name != wanted)
            {
                _notes.Add($"{item.Schema}.{item.Name}: the copy is called {name}, because another copied table has this name.");
            }
        }
    }

    /// <summary>Tells what a stopped copy leaves behind.</summary>
    /// <param name="tables">Created tables that could not be removed.</param>
    /// <returns>Sentences after the reason, or an empty string.</returns>
    private string Remains(List<string> tables)
    {
        var changed = _changed.Count == 0 ? string.Empty : $" Rows were already stored in {string.Join(", ", _changed)}.";
        var emptied = _emptied.Count == 0 ? string.Empty : $" The earlier rows were already removed from {string.Join(", ", _emptied)}.";
        var kept = tables.Count == 0 ? string.Empty : $" These new tables could not be removed: {string.Join(", ", tables)}.";
        return $"{changed}{emptied}{kept}";
    }

    /// <summary>Removes the rows of existing tables that refer to each other, in one transaction. A table cannot be emptied alone while others need its rows.</summary>
    /// <param name="tables">Copied tables, referenced ones first.</param>
    /// <param name="cancellationToken">Keeps the rows.</param>
    /// <returns>Completion of the work.</returns>
    private async Task EmptyAsync(List<(string Name, TransferRows Rows)> tables, CancellationToken cancellationToken)
    {
        if (plan.Existing is not ExistingTables.Replace)
        {
            return;
        }

        var models = new List<TableModel>();
        foreach (var (name, _) in tables)
        {
            if (_existing.TryGetValue(name, out var existing))
            {
                models.Add(await plan.Target.DescribeAsync(existing, cancellationToken).ConfigureAwait(false));
            }
        }

        var sorted = TableOrder.Sort(TableOrder.Related(models));
        if (sorted.Count == 0)
        {
            return;
        }

        progress.Report(new("Removing the earlier rows"));
        sorted.Reverse();
        var steps = TableCopy.Empty(plan.Target.Dialect, sorted);
        if (plan.Target is NativeSession native)
        {
            await native.Undo.TrackAsync(
                $"Remove the rows of {StatusText.Count(sorted.Count, "table")} before a copy",
                sorted,
                token => new(DesignRun.RunAsync(native, steps, null, token)),
                cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await DesignRun.RunAsync(plan.Target, steps, null, cancellationToken).ConfigureAwait(false);
        }

        foreach (var model in sorted)
        {
            _emptied.Add(model.Item.Name);
        }
    }

    /// <summary>Lists the tables of the destination schema.</summary>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Completion of the work.</returns>
    private async Task ReadExistingAsync(CancellationToken cancellationToken)
    {
        await foreach (var item in RelationList.ReadAsync(plan.Target, null, cancellationToken).ConfigureAwait(false))
        {
            if (RelationList.IsIn(plan.Target, item, plan.Schema))
            {
                _existing[item.Name] = item;
            }
        }
    }

    /// <summary>Reads the definitions and puts referenced tables first.</summary>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Rows of the tables with their names in the destination.</returns>
    private async Task<List<(string Name, TransferRows Rows)>> DescribeAsync(CancellationToken cancellationToken)
    {
        var rows = new List<(string Name, TransferRows Rows)>(plan.Items.Count);
        var models = new List<TableModel>(plan.Items.Count);
        foreach (var item in plan.Items)
        {
            var table = await TransferSource.FromRelationAsync(plan.Source, item, cancellationToken).ConfigureAwait(false);
            rows.Add((_names[item], table));
            models.Add(table.Table ?? new(item, [], [], [], [], []));
        }

        return TableOrder.Sort(models).ConvertAll(model => rows[models.IndexOf(model)]);
    }

    /// <summary>Copies one table.</summary>
    /// <param name="name">Name of the copy.</param>
    /// <param name="table">Rows with their definition.</param>
    /// <param name="part">Receives the progress.</param>
    /// <param name="cancellationToken">Undoes the copy of the table.</param>
    /// <returns>Whether the table was copied.</returns>
    private async Task<bool> CopyAsync(string name, TransferRows table, PartProgress part, CancellationToken cancellationToken)
    {
        var item = new CatalogItem(CatalogKind.Table, name, plan.Schema);
        var isKnown = _existing.TryGetValue(name, out var existing);
        if (table.Table is { } source)
        {
            _copies[(source.Item.Schema, source.Item.Name)] = existing ?? item;
        }

        if (isKnown && plan.Existing is ExistingTables.Skip)
        {
            _notes.Add($"{name}: the existing table was kept.");
            return false;
        }

        var rows = RawRows.Create(table, []);
        var import = isKnown ? await AddToAsync(rows, existing!, cancellationToken).ConfigureAwait(false) : CreatePlan(rows, item);
        if (!isKnown)
        {
            _existing[name] = item;
        }

        var result = await ImportRun.RunAsync(import with { Advice = Advice }, part, cancellationToken).ConfigureAwait(false);
        if (isKnown)
        {
            _changed.Add(name);
            _ = _emptied.Remove(existing!.Name);
        }
        else
        {
            _created.Push(item);
        }

        _rows += result.Stored;
        _rejected += result.Rejected;
        foreach (var problem in result.Problems)
        {
            _problems.Add($"{name}: {problem.Text}");
        }

        return true;
    }

    /// <summary>Describes a copy into a new table.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="item">New table.</param>
    /// <returns>Copy.</returns>
    private ImportPlan CreatePlan(RawRows rows, CatalogItem item)
    {
        var provider = TransferSource.ProviderOf(plan.Target);
        var columns = ImportMapping.ForNew(rows, CultureInfo.InvariantCulture, provider, TableCopy.AreSame(rows.Origin, plan.Target));
        var import = new ImportPlan(rows, columns, plan.Target, item, ImportMode.Create, CultureInfo.InvariantCulture) { SkipsErrors = plan.SkipsErrors };
        return plan.KeepsKeys
            ? import with { Definition = TableCopy.Definition(import, target => _copies.GetValueOrDefault((target.Schema, target.Name)), _indexNames, _notes) }
            : import with { Columns = Array.ConvertAll(columns, static column => column with { IsKey = false }) };
    }

    /// <summary>Describes a copy into an existing table.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="item">Existing table.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Copy.</returns>
    private async Task<ImportPlan> AddToAsync(RawRows rows, CatalogItem item, CancellationToken cancellationToken)
    {
        var model = await plan.Target.DescribeAsync(item, cancellationToken).ConfigureAwait(false);
        var mode = plan.Existing is ExistingTables.Replace ? ImportMode.Replace : ImportMode.Add;
        return new(rows, ImportMapping.ForExisting(rows, model), plan.Target, item, mode, CultureInfo.InvariantCulture) { Table = model, SkipsErrors = plan.SkipsErrors };
    }

    /// <summary>Removes the created tables, starting with the ones that refer to others.</summary>
    /// <returns>Tables that could not be removed.</returns>
    private async Task<List<string>> RemoveAsync()
    {
        var left = new List<string>();
        while (_created.TryPop(out var item))
        {
            if (!await TableCopy.TryRemoveAsync(plan.Target, item).ConfigureAwait(false))
            {
                left.Add(item.Name);
            }
        }

        return left;
    }
}
