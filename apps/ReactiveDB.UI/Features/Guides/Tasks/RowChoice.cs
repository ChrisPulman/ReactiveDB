// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features.Guides.Tasks;

/// <summary>Lets the user select one row by the value of a column.</summary>
/// <param name="form">Form.</param>
internal sealed class RowChoice(GuideForm form)
{
    /// <summary>Value name of the column.</summary>
    internal const string By = "by";

    /// <summary>Value name of the offered value.</summary>
    internal const string Value = "row";

    /// <summary>Value name of a value that is not offered.</summary>
    internal const string Other = "otherRow";

    /// <summary>Largest number of offered values.</summary>
    private const int Offered = 500;

    /// <summary>Describes the fields.</summary>
    /// <param name="label">Label of the column.</param>
    /// <param name="use">Preferred kind of column.</param>
    /// <returns>The fields.</returns>
    internal FormField[] Fields(string label, ColumnUse use) =>
    [
        form.ColumnField(By, label, use),
        FormField.Choice(Value, "is") with
        {
            DependsOn = [GuideForm.Table, By],
            Load = async (values, token) => values.Choice<TableModel>(GuideForm.Table) is { } table && form.Find(values, By) is { } column
                ? await ColumnValues.ReadAsync(form.Source, table, column.Name, Offered, token).ConfigureAwait(false)
                : [],
        },
        FormField.Text(Other, "or another value") with { Help = $"The first {Offered} values are offered above. Enter any other value here." },
    ];

    /// <summary>Writes the condition for the row.</summary>
    /// <param name="values">Values.</param>
    /// <returns>The SQL condition.</returns>
    /// <exception cref="ArgumentException">No value is chosen.</exception>
    internal string Condition(FormValues values)
    {
        var text = Text(values);
        return text.Length != 0
            ? $"{form.Value(values, By)} = {FilterValues.Literal(form.Source, form.Definition(values, By), text)}"
            : throw new ArgumentException("Choose a row to compare with.");
    }

    /// <summary>Describes the row.</summary>
    /// <param name="values">Values.</param>
    /// <returns>Display text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string Describe(FormValues values) => $"the row with {form.Name(values, By)} {Text(values)}";

    /// <summary>Gets the chosen value.</summary>
    /// <param name="values">Values.</param>
    /// <returns>The text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Text(FormValues values) => values.Text(Other) is { Length: > 0 } other ? other : values.Text(Value);
}
