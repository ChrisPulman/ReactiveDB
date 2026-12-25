// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features.Guides;

/// <summary>Describes the forms that add and change the columns of an answer.</summary>
/// <param name="question">Question.</param>
/// <param name="columns">Columns that it can use.</param>
internal sealed class FieldForm(Question question, QuestionColumns columns)
{
    /// <summary>Value of a choice that stands for a number typed by the user.</summary>
    private const string TypedNumber = "number";

    /// <summary>Value name of the chosen columns.</summary>
    private const string Chosen = "columns";

    /// <summary>Value name of the total.</summary>
    private const string Total = "total";

    /// <summary>Value name of the kind of value.</summary>
    private const string Shape = "shape";

    /// <summary>Value name of the column.</summary>
    private const string Column = "column";

    /// <summary>Value name of the period.</summary>
    private const string Period = "period";

    /// <summary>Value name of the calculation.</summary>
    private const string Kind = "kind";

    /// <summary>Value name of the second column.</summary>
    private const string Right = "right";

    /// <summary>Value name of the second number.</summary>
    private const string Number = "second";

    /// <summary>Value name of the formula.</summary>
    private const string Formula = "formula";

    /// <summary>Value name of the name in the answer.</summary>
    private const string Label = "label";

    /// <summary>Periods offered beside each date column.</summary>
    private static readonly DatePeriod[] CommonPeriods = [DatePeriod.Year, DatePeriod.Month, DatePeriod.Day];

    /// <summary>Gets the explanation of the formula.</summary>
    private string FormulaHelp => question.Tables.Count == 1 ? "A SQL expression with the columns of the table." : "A SQL expression. Write columns with their table, such as orders.id.";

    /// <summary>Asks for several columns.</summary>
    /// <param name="shell">Application.</param>
    /// <returns>The changed question, or null when the user canceled.</returns>
    internal async Task<Question?> AddColumnsAsync(AppShell shell)
    {
        var offers = new Dictionary<string, QuestionField>(StringComparer.Ordinal);
        var choices = new List<FormChoice>();
        foreach (var (column, model) in columns.All())
        {
            Offer(columns.Name(column), model.Type.ToLowerInvariant(), new(column.Name) { Column = column });
            if (!QuestionColumns.IsDate(columns.Kind(model)))
            {
                continue;
            }

            foreach (var period in CommonPeriods)
            {
                var field = new QuestionField(string.Empty) { Column = column, Period = period };
                Offer($"{QuestionText.Period(period)} of {columns.Name(column)}", string.Empty, field with { Label = QuestionText.Value(field) });
            }
        }

        var spec = new FormSpec("Add columns", "Add", [FormField.Columns(Chosen, "Columns of the answer", [.. choices]) with { IsRequired = true, Help = "Select with the mouse or the space bar." }])
        {
            Text = question.HasTotals ? "The totals are calculated for each combination of these values." : "The answer shows these columns. When you add a total, they form its groups.",
        };
        if (await FormDialog.ShowAsync(shell, spec) is not { } values)
        {
            return null;
        }

        // The groups come before their totals, as in the sentence that describes the answer.
        var fields = new List<QuestionField>(question.Fields);
        var total = fields.FindIndex(static field => field.Total is not TotalKind.None);
        var position = total < 0 ? fields.Count : total;
        foreach (var name in values.Columns(Chosen))
        {
            fields.Insert(position, offers[name]);
            position++;
        }

        return question with { Fields = Distinguish(fields) };

        void Offer(string name, string detail, QuestionField field)
        {
            offers.Add(name, field);
            choices.Add(new(name, null, detail));
        }
    }

    /// <summary>Asks for a total or calculation, or for the changes of a column of the answer.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="index">Position, or -1 for a new one.</param>
    /// <param name="total">Total suggested for a new one.</param>
    /// <returns>The changed question, or null when the user canceled.</returns>
    internal async Task<Question?> EditAsync(AppShell shell, int index, TotalKind total)
    {
        var numbers = new List<FormChoice>();
        var others = new List<FormChoice>();
        foreach (var (column, model) in columns.All())
        {
            (QuestionColumns.IsNumber(columns.Kind(model)) && ColumnFit.IsAmount(column.Name) ? numbers : others).Add(new(columns.Name(column), column));
        }

        var isNew = index < 0;
        var field = isNew ? new(string.Empty) { Total = total is TotalKind.Sum && numbers.Count == 0 ? TotalKind.Rows : total } : question.Fields[index];
        var spec = new FormSpec(Title(isNew, total), isNew ? "Add" : "Change", Describe(field, isNew && total is TotalKind.None, [.. numbers, .. others]))
        {
            Validate = values => Problem(values, index),
        };
        return await FormDialog.ShowAsync(shell, spec) is { } result ? question.PutField(index, Read(result)) : null;
    }

    /// <summary>Selects the title of the form.</summary>
    /// <param name="isNew">Whether a column is added.</param>
    /// <param name="total">Suggested total.</param>
    /// <returns>The title.</returns>
    private static string Title(bool isNew, TotalKind total)
    {
        if (!isNew)
        {
            return "Change a column of the answer";
        }

        return total is TotalKind.None ? "Add a calculation" : "Add a total";
    }

    /// <summary>Gives equal names a number.</summary>
    /// <param name="fields">Columns of the answer.</param>
    /// <returns>Columns with different names.</returns>
    private static List<QuestionField> Distinguish(List<QuestionField> fields)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < fields.Count; index++)
        {
            var field = fields[index];
            var label = field.Label;
            if (!used.Add(label) && field.Column is { } column)
            {
                label = $"{column.Table} {label}";
                for (var suffix = 2; !used.Add(label); suffix++)
                {
                    label = $"{column.Table} {field.Label} {suffix}";
                }
            }

            fields[index] = field with { Label = label };
        }

        return fields;
    }

    /// <summary>Reads the column of the answer from the form.</summary>
    /// <param name="values">Values.</param>
    /// <returns>The column with its name.</returns>
    private static QuestionField Read(FormValues values)
    {
        var field = Value(values);
        var label = values.Text(Label);
        return field with { Label = label.Length == 0 ? QuestionText.Value(field) : label };
    }

    /// <summary>Reads the value from the form.</summary>
    /// <param name="values">Values.</param>
    /// <returns>The column without a name.</returns>
    private static QuestionField Value(FormValues values)
    {
        var field = new QuestionField(string.Empty) { Total = values.Choice<TotalKind>(Total) };
        if (field.Total is TotalKind.Rows)
        {
            return field;
        }

        var column = values.Choice<QuestionColumn>(Column);
        return values.Choice<FieldShape>(Shape) switch
        {
            FieldShape.Formula => field with { Formula = values.Text(Formula) },
            FieldShape.Calculation when column is not null => field with
            {
                Calculation = new(column, values.Choice<CalculationKind>(Kind), values.Choice<QuestionColumn>(Right), values.Choice<QuestionColumn>(Right) is null ? values.Number(Number) ?? 0 : 0),
            },
            _ => field with { Column = column, Period = values.Choice<DatePeriod>(Period) },
        };
    }

    /// <summary>Selects the first second value.</summary>
    /// <param name="calculation">Calculation to change, or null.</param>
    /// <param name="offered">Offered columns.</param>
    /// <returns>The value of the choice.</returns>
    private static object? SecondDefault(Calculation? calculation, FormChoice[] offered)
    {
        if (calculation is not null)
        {
            return (object?)calculation.Right ?? TypedNumber;
        }

        return offered.Length > 1 ? offered[1].Result : TypedNumber;
    }

    /// <summary>Lists the periods.</summary>
    /// <returns>Choices.</returns>
    private static FormChoice[] Periods()
    {
        var periods = Enum.GetValues<DatePeriod>();
        return Array.ConvertAll(periods, static period => new FormChoice(period is DatePeriod.None ? "Exact value" : $"Each {QuestionText.Period(period)}", period));
    }

    /// <summary>Reports whether the total needs a value.</summary>
    /// <param name="values">Values.</param>
    /// <returns>Whether it is not the number of rows.</returns>
    private static bool HasValue(FormValues values) => values.Choice<TotalKind>(Total) is not TotalKind.Rows;

    /// <summary>Compares the kind of value.</summary>
    /// <param name="values">Values.</param>
    /// <param name="shape">Kind.</param>
    /// <returns>Whether it is selected.</returns>
    private static bool Is(FormValues values, FieldShape shape) => values.Choice<FieldShape>(Shape) == shape;

    /// <summary>Reports whether two values are used.</summary>
    /// <param name="values">Values.</param>
    /// <returns>Whether the inputs of a calculation are needed.</returns>
    private static bool Calculates(FormValues values) => HasValue(values) && Is(values, FieldShape.Calculation);

    /// <summary>Explains a formula that cannot be used.</summary>
    /// <param name="formula">Formula.</param>
    /// <returns>The problem, or null.</returns>
    private static string? Reject(string formula)
    {
        try
        {
            _ = SqlFormula.Check(formula);
            return null;
        }
        catch (ArgumentException error)
        {
            return error.Message;
        }
    }

    /// <summary>Finds what a column of the answer is made of.</summary>
    /// <param name="field">Column of the answer.</param>
    /// <returns>The kind of value.</returns>
    private static FieldShape ShapeOf(QuestionField field) => field switch
    {
        { Formula: not null } => FieldShape.Formula,
        { Calculation: not null } => FieldShape.Calculation,
        _ => FieldShape.Column,
    };

    /// <summary>Describes the inputs.</summary>
    /// <param name="field">First values.</param>
    /// <param name="calculates">Whether to start with a calculation.</param>
    /// <param name="offered">Columns, numbers first.</param>
    /// <returns>The fields.</returns>
    private FormField[] Describe(QuestionField field, bool calculates, FormChoice[] offered)
    {
        var calculation = field.Calculation;
        var shape = calculates ? FieldShape.Calculation : ShapeOf(field);
        return
        [
            FormField.Choice(
                Total,
                "Show",
                new("Each value", TotalKind.None),
                new("Number of rows", TotalKind.Rows),
                new("Sum", TotalKind.Sum),
                new("Average", TotalKind.Average),
                new("Smallest value", TotalKind.Minimum),
                new("Largest value", TotalKind.Maximum),
                new("Number of different values", TotalKind.Distinct)) with { Default = field.Total },
            FormField.Choice(Shape, "Of", new("A column", FieldShape.Column), new("Two values calculated together", FieldShape.Calculation), new("A formula in SQL", FieldShape.Formula))
                with { Default = shape, IsVisible = HasValue },
            FormField.Choice(Column, "Column", offered) with { Default = field.Column ?? calculation?.Left, IsVisible = static values => HasValue(values) && !Is(values, FieldShape.Formula) },
            FormField.Choice(Period, "Period", Periods()) with { Default = field.Period, IsVisible = values => HasValue(values) && Is(values, FieldShape.Column) && IsDate(values) },
            FormField.Choice(
                Kind,
                "Calculation",
                new("multiplied by", CalculationKind.Multiply),
                new("divided by", CalculationKind.Divide),
                new("plus", CalculationKind.Add),
                new("minus", CalculationKind.Subtract),
                new("in percent of", CalculationKind.Percent),
                new("days until", CalculationKind.Days),
                new("joined as text with", CalculationKind.Join)) with { Default = calculation?.Kind ?? CalculationKind.Multiply, IsVisible = Calculates },
            FormField.Choice(Right, "Second value", [.. offered, new("A number", TypedNumber)])
                with { Default = SecondDefault(calculation, offered), IsVisible = Calculates },
            FormField.Number(Number, "Number", calculation is { Right: null } ? calculation.Number : 1)
                with { IsVisible = static values => Calculates(values) && values[Right] is TypedNumber, IsRequired = true },
            FormField.Text(Formula, "Formula", field.Formula ?? string.Empty) with
            {
                Placeholder = "quantity * price",
                Help = FormulaHelp,
                IsVisible = static values => HasValue(values) && Is(values, FieldShape.Formula),
                IsRequired = true,
                Validate = static values => Reject(values.Text(Formula)),
            },
            FormField.Text(Label, "Name in the answer", field.Label == QuestionText.Value(field) ? string.Empty : field.Label) with { Suggest = static values => QuestionText.Value(Value(values)) },
        ];
    }

    /// <summary>Reports whether the selected column holds dates.</summary>
    /// <param name="values">Values.</param>
    /// <returns>Whether periods apply.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private bool IsDate(FormValues values) => QuestionColumns.IsDate(columns.Kind(values.Choice<QuestionColumn>(Column)));

    /// <summary>Finds a combination that cannot work.</summary>
    /// <param name="values">Values.</param>
    /// <param name="index">Position of the changed column, or -1.</param>
    /// <returns>The problem, or null.</returns>
    private string? Problem(FormValues values, int index)
    {
        var field = Read(values);
        if (question.IndexOf(field.Label) is var other and >= 0 && other != index)
        {
            return $"The answer already has a column named {field.Label}. Choose another name.";
        }

        var isSum = field.Total is TotalKind.Sum or TotalKind.Average;
        return isSum && field.Column is { } column && !columns.CanAdd(column) ? $"{column.Name} holds no numbers. Choose another column, or count the rows." : null;
    }
}
