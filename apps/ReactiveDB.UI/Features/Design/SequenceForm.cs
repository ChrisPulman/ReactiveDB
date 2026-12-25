// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Features.Design;

/// <summary>Creates and changes sequences.</summary>
internal static class SequenceForm
{
    /// <summary>First value, or the next one of a stored sequence.</summary>
    private const string StartField = "start";

    /// <summary>Difference between two values.</summary>
    private const string StepField = "step";

    /// <summary>Smallest value.</summary>
    private const string MinimumField = "minimum";

    /// <summary>Largest value.</summary>
    private const string MaximumField = "maximum";

    /// <summary>Whether the sequence starts again after its last value.</summary>
    private const string CyclesField = "cycles";

    /// <summary>Asks for a new sequence.</summary>
    /// <param name="target">Selected source and entry.</param>
    /// <returns>Completion of the dialog.</returns>
    internal static async Task CreateAsync(CommandTarget target)
    {
        var (shell, session) = (target.Shell, target.Source);
        var isNative = session is NativeSession;
        var (_, place) = await shell.Work.RunAsync("Reading the schemas", token => isNative
            ? Task.FromResult(new DesignPlace(null, []))
            : DesignPlace.ReadAsync(session, target.Item, token));
        if (place is null)
        {
            return;
        }

        List<FormField> fields = [.. PlaceFields.Create(place), .. Fields(new(), 1, "First value")];
        var form = new ObjectForm(session, "New sequence", "Create sequence", fields, Write)
        {
            Text = isNative
                ? "A sequence hands out numbers, for example for new rows. Use it as the default value nextval('name') of a column."
                : "A sequence hands out numbers, for example for new rows.",
            After = Item,
            Done = static values => $"Created {values.Text(PlaceFields.NameField)}.",
        };
        await ObjectPage.OpenNewAsync(shell, session, await form.ShowAsync(shell));

        CatalogItem Item(FormValues values) => PlaceFields.Read(place, CatalogKind.Sequence, values);

        IReadOnlyList<DesignStep> Write(FormValues values) => session.Dialect.Create(new SchemaObject(Item(values)) { Sequence = Read(values, values.Whole(StartField, 1)) });
    }

    /// <summary>Asks for other settings of a sequence.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <param name="item">Sequence.</param>
    /// <returns>Completion of the dialog.</returns>
    internal static async Task ChangeAsync(AppShell shell, IDataSession session, CatalogItem item)
    {
        var (_, details) = await shell.Work.RunAsync($"Reading {item.Name}", token => session.Catalog!.SequenceAsync(item, token).AsTask());
        if (details is null)
        {
            return;
        }

        var (stored, next) = (SequenceSteps.Read(details), SequenceSteps.Next(details));
        _ = await new ObjectForm(session, $"Change sequence {item.Name}", "Change sequence", Fields(stored, next, "Next value"), values =>
            SequenceSteps.Change(session.Dialect, details, details.Item, Read(values, stored.Start), values.Whole(StartField, next)))
        {
            Text = "Rows that already have a number keep it. A smaller next value can hand out numbers that are in use.",
            Before = item,
            Done = _ => $"Changed {item.Name}.",
        }.ShowAsync(shell);
    }

    /// <summary>Creates the questions.</summary>
    /// <param name="sequence">Current settings.</param>
    /// <param name="start">Current value of the first question.</param>
    /// <param name="label">Text of the first question.</param>
    /// <returns>The fields.</returns>
    private static FormField[] Fields(SequenceModel sequence, long start, string label) =>
    [
        FormField.Number(StartField, label, start) with { IsRequired = true, IsWhole = true, Minimum = long.MinValue, Maximum = long.MaxValue },
        FormField.Number(StepField, "Difference between values", sequence.Increment) with
        {
            IsRequired = true,
            IsWhole = true,
            Minimum = long.MinValue,
            Maximum = long.MaxValue,
            Validate = static values => values.Whole(StepField) == 0 ? "Enter a number other than 0." : null,
        },
        FormField.Number(MinimumField, "Smallest value (optional)", sequence.Minimum) with { IsWhole = true, Minimum = long.MinValue, Maximum = long.MaxValue },
        FormField.Number(MaximumField, "Largest value (optional)", sequence.Maximum) with { IsWhole = true, Minimum = long.MinValue, Maximum = long.MaxValue },
        FormField.Check(CyclesField, "Start again after the last value", sequence.Cycles),
    ];

    /// <summary>Reads the settings.</summary>
    /// <param name="values">Answers.</param>
    /// <param name="start">First value.</param>
    /// <returns>The settings.</returns>
    private static SequenceModel Read(FormValues values, long start) =>
        new(start, values.Whole(StepField, 1), Bound(values, MinimumField), Bound(values, MaximumField), values.Flag(CyclesField));

    /// <summary>Reads an optional limit.</summary>
    /// <param name="values">Answers.</param>
    /// <param name="field">Field.</param>
    /// <returns>The limit, or null.</returns>
    private static long? Bound(FormValues values, string field) => values.Number(field) is null ? null : values.Whole(field);
}
