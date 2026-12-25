// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features.Guides;

/// <summary>Describes the form that adds and changes a condition of a question.</summary>
/// <param name="source">Source.</param>
/// <param name="question">Question.</param>
/// <param name="columns">Columns that it can use.</param>
internal sealed class FilterForm(GuideSource source, Question question, QuestionColumns columns)
{
    /// <summary>Largest number of values offered for a column.</summary>
    private const int MaximumValues = 300;

    /// <summary>Value name of the column or total.</summary>
    private const string Target = "target";

    /// <summary>Value name of the comparison.</summary>
    private const string Comparison = "comparison";

    /// <summary>Value name of a text.</summary>
    private const string Text = "text";

    /// <summary>Value name of a number.</summary>
    private const string Number = "number";

    /// <summary>Value name of the end of a range of numbers.</summary>
    private const string LastNumber = "lastNumber";

    /// <summary>Value name of a date.</summary>
    private const string Date = "date";

    /// <summary>Value name of the end of a range of dates.</summary>
    private const string LastDate = "lastDate";

    /// <summary>Value name of the selected values.</summary>
    private const string Several = "several";

    /// <summary>Comparisons offered for numbers.</summary>
    private static readonly FilterOperator[] NumberComparisons =
    [
        FilterOperator.Equal, FilterOperator.NotEqual, FilterOperator.Greater, FilterOperator.GreaterOrEqual, FilterOperator.Less, FilterOperator.LessOrEqual,
        FilterOperator.Between, FilterOperator.IsEmpty, FilterOperator.IsNotEmpty,
    ];

    /// <summary>Comparisons offered for texts.</summary>
    private static readonly FilterOperator[] TextComparisons =
    [
        FilterOperator.Equal, FilterOperator.NotEqual, FilterOperator.OneOf, FilterOperator.Contains, FilterOperator.StartsWith, FilterOperator.EndsWith,
        FilterOperator.IsEmpty, FilterOperator.IsNotEmpty,
    ];

    /// <summary>Lists the comparisons that suit a kind of values.</summary>
    /// <param name="kind">Kind of values.</param>
    /// <param name="isTotal">Whether a total or calculation is compared.</param>
    /// <returns>Choices.</returns>
    internal static FormChoice[] Comparisons(ValueKind kind, bool isTotal)
    {
        if (QuestionColumns.IsDate(kind))
        {
            return
            [
                new("is between", FilterOperator.Between),
                new("is on", FilterOperator.Equal),
                new("is before", FilterOperator.Less),
                new("is on or before", FilterOperator.LessOrEqual),
                new("is after", FilterOperator.Greater),
                new("is on or after", FilterOperator.GreaterOrEqual),
                new("is empty", FilterOperator.IsEmpty),
                new("is not empty", FilterOperator.IsNotEmpty),
            ];
        }

        var comparisons = QuestionColumns.IsNumber(kind) || isTotal ? NumberComparisons : TextComparisons;
        return Array.ConvertAll(comparisons, static comparison => new FormChoice(QuestionText.Operator(comparison), comparison));
    }

    /// <summary>Asks for a condition.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="index">Position, or -1 for a new one.</param>
    /// <returns>The changed question, or null when the user canceled.</returns>
    internal async Task<Question?> EditAsync(AppShell shell, int index)
    {
        var filter = index < 0 ? new(FilterOperator.Equal, []) : question.Filters[index];
        var spec = new FormSpec(index < 0 ? "Add a condition" : "Change a condition", index < 0 ? "Add" : "Change", Describe(filter)) { Validate = Problem };
        return await FormDialog.ShowAsync(shell, spec) is { } values ? question with { Filters = question.Filters.Put(index, Read(values)) } : null;
    }

    /// <summary>Reads the selected comparison.</summary>
    /// <param name="values">Values.</param>
    /// <returns>The comparison.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static FilterOperator Selected(FormValues values) => values.Choice<FilterOperator>(Comparison);

    /// <summary>Reports whether the comparison needs a value.</summary>
    /// <param name="values">Values.</param>
    /// <returns>Whether something must be entered.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool NeedsValue(FormValues values) => Selected(values) is not (FilterOperator.IsEmpty or FilterOperator.IsNotEmpty);

    /// <summary>Writes a number without regional formats.</summary>
    /// <param name="values">Values.</param>
    /// <param name="id">Value name.</param>
    /// <returns>Text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string NumberText(FormValues values, string id) => (values.Number(id) ?? 0).ToString(CultureInfo.InvariantCulture);

    /// <summary>Writes a date without regional formats.</summary>
    /// <param name="values">Values.</param>
    /// <param name="id">Value name.</param>
    /// <returns>Text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string DateText(FormValues values, string id) => (values.Date(id) ?? default).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Reads a date.</summary>
    /// <param name="filter">Condition.</param>
    /// <param name="index">Position of the value.</param>
    /// <returns>The date, or null.</returns>
    private static DateOnly? FirstDate(QuestionFilter filter, int index) =>
        index < filter.Values.Count && DateTime.TryParse(filter.Values[index], CultureInfo.InvariantCulture, out var moment) ? DateOnly.FromDateTime(moment) : null;

    /// <summary>Reads a number.</summary>
    /// <param name="filter">Condition.</param>
    /// <param name="index">Position of the value.</param>
    /// <returns>The number, or null.</returns>
    private static decimal? FirstNumber(QuestionFilter filter, int index) =>
        index < filter.Values.Count && decimal.TryParse(filter.Values[index], NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;

    /// <summary>Describes the inputs.</summary>
    /// <param name="filter">First values.</param>
    /// <returns>The fields.</returns>
    private FormField[] Describe(QuestionFilter filter)
    {
        var targets = new List<FormChoice>();
        foreach (var (column, _) in columns.All())
        {
            targets.Add(new(columns.Name(column), column));
        }

        foreach (var field in question.Fields)
        {
            if (field.Total is not TotalKind.None || field.Column is null)
            {
                targets.Add(new(field.Label, field.Label));
            }
        }

        return
        [
            FormField.Choice(Target, "Value", [.. targets]) with { Default = (object?)filter.Column ?? filter.Label },
            FormField.Choice(Comparison, "Comparison") with
            {
                Default = filter.Operator,
                DependsOn = [Target],
                Load = (values, _) => Task.FromResult<IReadOnlyList<FormChoice>>(Comparisons(Kind(values), values.Choice<string>(Target) is not null)),
            },
            FormField.EditableChoice(Text, "Text") with
            {
                Default = filter.Values.Count == 1 ? filter.Values[0] : null,
                DependsOn = [Target],
                Load = OfferAsync,
                IsVisible = values => NeedsValue(values) && IsText(values) && Selected(values) is not FilterOperator.OneOf,
                IsRequired = true,
            },
            FormField.Columns(Several, "Values", Array.ConvertAll([.. filter.Values], static value => new FormChoice(value, null, string.Empty, true))) with
            {
                DependsOn = [Target],
                Load = (values, token) => OfferSeveralAsync(filter, values, token),
                IsVisible = values => IsText(values) && Selected(values) is FilterOperator.OneOf,
                IsRequired = true,
                Help = $"The first {MaximumValues} different values.",
            },
            FormField.Number(Number, "Number", FirstNumber(filter, 0)) with { IsVisible = values => NeedsValue(values) && IsNumber(values), IsRequired = true },
            FormField.Number(LastNumber, "Up to", FirstNumber(filter, 1)) with { IsVisible = values => Selected(values) is FilterOperator.Between && IsNumber(values), IsRequired = true },
            FormField.Date(Date, "Date", FirstDate(filter, 0)) with { IsVisible = values => NeedsValue(values) && QuestionColumns.IsDate(Kind(values)), IsRequired = true },
            FormField.Date(LastDate, "Up to and including", FirstDate(filter, 1))
                with { IsVisible = values => Selected(values) is FilterOperator.Between && QuestionColumns.IsDate(Kind(values)), IsRequired = true },
        ];
    }

    /// <summary>Finds how the values of the target are typed.</summary>
    /// <param name="values">Values.</param>
    /// <returns>The kind.</returns>
    private ValueKind Kind(FormValues values)
    {
        if (values.Choice<string>(Target) is not { } label)
        {
            return columns.Kind(values.Choice<QuestionColumn>(Target));
        }

        var field = question.Fields[Math.Max(0, question.IndexOf(label))];
        return field.Total is TotalKind.Minimum or TotalKind.Maximum && field.Column is { } column ? columns.Kind(column) : ValueKind.Number;
    }

    /// <summary>Reports whether the target is compared with a number.</summary>
    /// <param name="values">Values.</param>
    /// <returns>Whether a number is entered.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private bool IsNumber(FormValues values) => QuestionColumns.IsNumber(Kind(values));

    /// <summary>Reports whether the target is compared with a text.</summary>
    /// <param name="values">Values.</param>
    /// <returns>Whether a text is entered.</returns>
    private bool IsText(FormValues values) => Kind(values) is var kind && !QuestionColumns.IsNumber(kind) && !QuestionColumns.IsDate(kind);

    /// <summary>Reads the condition from the form.</summary>
    /// <param name="values">Values.</param>
    /// <returns>The condition.</returns>
    private QuestionFilter Read(FormValues values)
    {
        var comparison = Selected(values);
        var isRange = comparison is FilterOperator.Between;
        string[] entered = Kind(values) switch
        {
            _ when !NeedsValue(values) => [],
            var kind when QuestionColumns.IsDate(kind) => isRange ? [DateText(values, Date), DateText(values, LastDate)] : [DateText(values, Date)],
            var kind when QuestionColumns.IsNumber(kind) => isRange ? [NumberText(values, Number), NumberText(values, LastNumber)] : [NumberText(values, Number)],
            _ => comparison is FilterOperator.OneOf ? [.. values.Columns(Several)] : [values.Text(Text)],
        };
        return new(comparison, entered) { Column = values.Choice<QuestionColumn>(Target), Label = values.Choice<string>(Target) };
    }

    /// <summary>Finds a value that does not suit the column.</summary>
    /// <param name="values">Values.</param>
    /// <returns>The problem, or null.</returns>
    private string? Problem(FormValues values)
    {
        var filter = Read(values);
        if (filter.Column is not { } column || columns.All().Find(entry => entry.Column == column).Model is not { } model)
        {
            return null;
        }

        try
        {
            _ = FilterValues.Convert(source, model, filter);
            return null;
        }
        catch (ArgumentException error)
        {
            return error.Message;
        }
    }

    /// <summary>Reads the different values of a text column.</summary>
    /// <param name="values">Values.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Choices.</returns>
    private async Task<IReadOnlyList<FormChoice>> OfferAsync(FormValues values, CancellationToken cancellationToken) =>
        values.Choice<QuestionColumn>(Target) is { } column && IsText(values)
            ? await ColumnValues.ReadAsync(source, columns.Table(column), column.Name, MaximumValues, cancellationToken).ConfigureAwait(false)
            : [];

    /// <summary>Reads the different values of a text column, and adds those of the condition that no row has at the moment or that are not among the first ones.</summary>
    /// <param name="filter">Condition that is changed.</param>
    /// <param name="values">Values.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Choices.</returns>
    private async Task<IReadOnlyList<FormChoice>> OfferSeveralAsync(QuestionFilter filter, FormValues values, CancellationToken cancellationToken)
    {
        var offered = await OfferAsync(values, cancellationToken).ConfigureAwait(false);
        if (filter.Operator is not FilterOperator.OneOf || values.Choice<QuestionColumn>(Target) != filter.Column || values.Choice<string>(Target) != filter.Label)
        {
            return offered;
        }

        var missing = new HashSet<string>(filter.Values, StringComparer.Ordinal);
        var choices = new List<FormChoice>(offered.Count + missing.Count);
        foreach (var choice in offered)
        {
            choices.Add(choice with { IsChecked = missing.Remove(choice.Text) });
        }

        foreach (var value in missing)
        {
            choices.Add(new(value, null, string.Empty, true));
        }

        return choices;
    }
}
