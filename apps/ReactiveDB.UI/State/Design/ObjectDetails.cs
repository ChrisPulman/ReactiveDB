// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>What a page shows about a sequence, function, index or trigger.</summary>
/// <param name="Item">Entry.</param>
/// <param name="Facts">Labels with their values.</param>
/// <param name="Definition">Statement that creates it, or null when the source does not show it.</param>
/// <param name="Note">Remark, or an empty text.</param>
internal sealed record ObjectDetails(CatalogItem Item, IReadOnlyList<(string Label, string Value)> Facts, string? Definition, string Note)
{
    /// <summary>Gets the function or procedure, or null for other entries.</summary>
    internal RoutineDetails? Routine { get; private init; }

    /// <summary>Gets the entries that use this one.</summary>
    internal IReadOnlyList<DependentModel> Users { get; private init; } = [];

    /// <summary>Reads an entry.</summary>
    /// <param name="session">Source.</param>
    /// <param name="item">Sequence, function, index or trigger.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The details.</returns>
    internal static async Task<ObjectDetails> ReadAsync(IDataSession session, CatalogItem item, CancellationToken cancellationToken)
    {
        var details = item.Kind switch
        {
            CatalogKind.Sequence => Describe(await session.Catalog!.SequenceAsync(item, cancellationToken).ConfigureAwait(false)),
            CatalogKind.Routine => Describe(await session.Catalog!.RoutineAsync(item, cancellationToken).ConfigureAwait(false)),
            _ => Describe(await session.DescribeAsync(new(CatalogKind.Table, item.Owner!, item.Schema, null, item.Database), cancellationToken).ConfigureAwait(false), item),
        };
        return details with { Users = await Dependents.FindAsync(session, item, cancellationToken).ConfigureAwait(false) ?? [] };
    }

    /// <summary>Describes a sequence.</summary>
    /// <param name="sequence">Sequence.</param>
    /// <returns>The details.</returns>
    private static ObjectDetails Describe(SequenceDetails sequence)
    {
        var settings = SequenceSteps.Read(sequence);

        // A sequence that counts up starts again at its smallest value, which is worth knowing even when nobody chose it.
        var smallest = settings.Minimum ?? (settings.Increment > 0 ? (Int128?)sequence.Minimum : null);
        var largest = settings.Maximum ?? (settings.Increment < 0 ? (Int128?)sequence.Maximum : null);
        List<(string Label, string Value)> facts =
        [
            ("Next value", $"{SequenceSteps.Next(sequence):N0}"),
            ("First value", $"{settings.Start:N0}"),
            ("Difference between values", $"{settings.Increment:N0}"),
            ("Smallest value", smallest is { } minimum ? $"{minimum:N0}" : "No limit"),
            ("Largest value", largest is { } maximum ? $"{maximum:N0}" : "No limit"),
            ("After the last value", settings.Cycles ? "Starts again" : "Stops"),
        ];
        if (sequence.Owner is { } owner)
        {
            facts.Add(("Belongs to", owner));
        }

        return new(sequence.Item, facts, sequence.Definition, string.Empty);
    }

    /// <summary>Describes a function or procedure.</summary>
    /// <param name="routine">Function or procedure.</param>
    /// <returns>The details.</returns>
    private static ObjectDetails Describe(RoutineDetails routine)
    {
        var parameters = SqlList.Map(routine.Parameters, static parameter =>
        {
            var mode = parameter.Mode is RoutineCall.Input ? string.Empty : $"{parameter.Mode.ToLowerInvariant()} ";
            return $"{mode}{parameter.Name} {parameter.Type}{(parameter.Default is null ? null : $" = {parameter.Default}")}".Trim();
        });
        List<(string Label, string Value)> facts = [("Parameters", parameters.Length == 0 ? "None" : string.Join(Environment.NewLine, parameters))];
        AddFact(facts, "Returns", routine.Returns);
        AddFact(facts, "Language", routine.Language);
        return new(routine.Item, facts, routine.Definition, routine.Note ?? string.Empty) { Routine = routine };
    }

    /// <summary>Describes an index or trigger.</summary>
    /// <param name="table">Table that owns it.</param>
    /// <param name="item">Index or trigger.</param>
    /// <returns>The details.</returns>
    private static ObjectDetails Describe(TableModel table, CatalogItem item)
    {
        var line = PartEdits.Locate(table, item);
        List<(string Label, string Value)> facts = [("Table", table.Item.Name)];
        if (line.Part is DesignPart.Triggers)
        {
            var trigger = table.Triggers[line.Index];
            AddFact(facts, "Runs", CatalogEntries.Sentence(trigger.Detail));
            return new(item, facts, trigger.Definition, string.Empty);
        }

        var index = table.Indexes[line.Index];
        facts.Add(("Columns", string.Join(SqlList.Comma, IndexOrder.Read(index))));
        facts.Add(("Same values", index.IsUnique ? "Only once" : "Allowed"));
        AddFact(facts, "Kind", index.Method);
        AddFact(facts, "Only rows where", index.Filter);
        return new(item, facts, index.Definition, string.Empty);
    }

    /// <summary>Adds a value that not every source has.</summary>
    /// <param name="facts">Destination.</param>
    /// <param name="label">Label.</param>
    /// <param name="value">Value, or null.</param>
    private static void AddFact(List<(string Label, string Value)> facts, string label, string? value)
    {
        if (!string.IsNullOrEmpty(value))
        {
            facts.Add((label, value));
        }
    }
}
