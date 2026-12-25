// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features.Guides.Tasks;

/// <summary>Tasks that change values in rows.</summary>
internal static class ChangeTasks
{
    /// <summary>Value name of the changed column.</summary>
    private const string Column = "column";

    /// <summary>Value name of the way in which the new value is found.</summary>
    private const string How = "how";

    /// <summary>Value name of the entered value.</summary>
    private const string Entered = "entered";

    /// <summary>Value name of the searched text.</summary>
    private const string Searched = "searched";

    /// <summary>Value name of the choice to compare the whole value.</summary>
    private const string IsWhole = "whole";

    /// <summary>Value name of the choice to treat empty texts as missing.</summary>
    private const string Blank = "blank";

    /// <summary>Way that uses the most frequent value.</summary>
    private const string Frequent = "frequent";

    /// <summary>Way that uses the average.</summary>
    private const string Average = "average";

    /// <summary>Way that removes the value.</summary>
    private const string Nothing = "nothing";

    /// <summary>Way that multiplies.</summary>
    private const string Multiplied = "*";

    /// <summary>Way that adds.</summary>
    private const string Added = "+";

    /// <summary>Way that removes spaces.</summary>
    private const string Trimmed = "trim";

    /// <summary>Gets the tasks.</summary>
    internal static IReadOnlyList<GuideTask> All { get; } =
    [
        new("fill-empty", "Fill empty values", "Replaces missing values by a value of your choice, the most frequent one or the average.", GuideTopic.Changes, FillFields, Fill)
            { Words = "null missing default impute clean", Changes = true },
        new("find-replace", "Find and replace", "Replaces a text in a column, everywhere or only where it is the whole value.", GuideTopic.Changes, ReplaceFields, Replace)
            { Words = "substitute correct rename text", Changes = true },
        new("change-values", "Change many values", "Sets, calculates or tidies the values of a column in all rows or only in some.", GuideTopic.Changes, SetFields, Set)
            { Words = "bulk mass update multiply increase uppercase lowercase trim", Changes = true },
    ];

    /// <summary>Describes the choices for missing values.</summary>
    /// <param name="form">Form.</param>
    /// <returns>The fields.</returns>
    private static FormField[] FillFields(GuideForm form) =>
    [
        form.ChangedField(ColumnUse.Any),
        FormField.Choice(Column, "Fill the empty values of") with
        {
            DependsOn = [GuideForm.Table],
            IsRequired = true,
            Load = (values, token) => EmptyAsync(form, values, token),
        },
        FormField.Choice(How, "With") with { DependsOn = [GuideForm.Table, Column], Load = (values, _) => Task.FromResult<IReadOnlyList<FormChoice>>(Ways(form, values)) },
        FormField.Text(Entered, "Value") with { IsVisible = static values => values.Text(How).Length == 0, Hint = values => TaskFields.WritingHint(form, values, Column) },
        FormField.Check(Blank, "Texts with nothing or only spaces are empty too", true) with { IsVisible = values => IsText(form, values) },
    ];

    /// <summary>Lists the columns with the number of their missing values, the most first.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Choices.</returns>
    private static async Task<IReadOnlyList<FormChoice>> EmptyAsync(GuideForm form, FormValues values, CancellationToken cancellationToken)
    {
        var choices = new List<FormChoice>();
        if (values.Choice<TableModel>(GuideForm.Table) is not { } table)
        {
            return choices;
        }

        var optional = new List<ColumnModel>();
        foreach (var column in table.Columns)
        {
            if (!column.Required && !column.IsWritten && ColumnFit.IsUsable(form.Source, column) && !SqlList.Contains(table.RowKey, column.Name))
            {
                optional.Add(column);
            }
        }

        if (optional.Count == 0)
        {
            return choices;
        }

        var counts = SqlList.Map(optional, column => $"count(*) - count({form.Read(column.Name)})");
        var sql = $"SELECT {string.Join(SqlList.Comma, counts)} FROM {form.From(values)}";
        var result = await form.Source.Session.ExecuteAsync(sql, cancellationToken).ConfigureAwait(false);
        var missing = new List<(long Count, ColumnModel Column)>();
        await foreach (var row in result.Rows!.Rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            for (var index = 0; index < optional.Count; index++)
            {
                missing.Add((Convert.ToInt64(row[index], CultureInfo.InvariantCulture), optional[index]));
            }
        }

        // The sort keeps the order of equal counts, because the position decides then.
        missing.Sort((left, right) => left.Count == right.Count ? optional.IndexOf(left.Column).CompareTo(optional.IndexOf(right.Column)) : right.Count.CompareTo(left.Count));
        return missing.ConvertAll(static entry => new FormChoice(entry.Column.Name, entry.Column.Name, $"{entry.Count:N0} empty"));
    }

    /// <summary>Lists the ways to find a value for a column.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>Choices.</returns>
    private static List<FormChoice> Ways(GuideForm form, FormValues values)
    {
        var choices = new List<FormChoice> { new("the most frequent value", Frequent), new("a value that I enter", string.Empty) };
        if (Find(form, values) is { } column && QuestionColumns.IsNumber(form.Source.Format(column).Kind))
        {
            choices.Insert(1, new("the average", Average));
        }

        return choices;
    }

    /// <summary>Gets the changed column.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>The definition, or null while none is chosen.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ColumnModel? Find(GuideForm form, FormValues values) => values.Choice<TableModel>(GuideForm.Table) is null ? null : form.Find(values, Column);

    /// <summary>Reports whether the changed column holds texts.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>Whether text functions apply.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool IsText(GuideForm form, FormValues values) => Find(form, values) is { } column && form.Source.Format(column).Kind is ValueKind.Text;

    /// <summary>Writes the entered value.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>The SQL literal for the changed column.</returns>
    /// <exception cref="ArgumentException">No value is entered, or it does not suit the column.</exception>
    private static string New(GuideForm form, FormValues values) => values.Text(Entered) is { Length: > 0 } text
        ? FilterValues.Literal(form.Source, form.Definition(values, Column), text)
        : throw new ArgumentException("Enter the new value.");

    /// <summary>Writes the replacement of missing values.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>The preview and the change.</returns>
    /// <exception cref="ArgumentException">No value is entered.</exception>
    private static GuideScript Fill(GuideForm form, FormValues values)
    {
        var table = form.Model(values);
        var column = form.Value(values, Column);
        var isBlank = IsText(form, values) && values.Flag(Blank);
        var empty = isBlank ? $"({column} IS NULL OR trim({column}) = '')" : $"{column} IS NULL";
        var from = form.From(values);
        var filled = isBlank ? $"trim({column}) <> ''" : $"{column} IS NOT NULL";

        // The inner query is complete before the change starts, which MySQL and MariaDB require.
        var value = values.Text(How) switch
        {
            Frequent => $"(SELECT {form.Parts.Top(1)}v FROM (SELECT {column} AS v, count(*) AS n FROM {from} WHERE {filled} GROUP BY {column}) AS q ORDER BY n DESC, v{form.Parts.Limit(1)})",
            Average => $"(SELECT v FROM (SELECT {form.Parts.Total(TotalKind.Average, column)} AS v FROM {from}) AS q)",
            _ => New(form, values),
        };
        var meaning = $"Rows of {table.Item.Name} without a value in {form.Name(values, Column)}, before and after.";
        return Change(form, values, meaning, value, empty, values.Text(How) is Average);
    }

    /// <summary>Describes the choices of a replacement.</summary>
    /// <param name="form">Form.</param>
    /// <returns>The fields.</returns>
    private static FormField[] ReplaceFields(GuideForm form) =>
    [
        FormField.Text(Searched, "Find") with { IsRequired = true, KeepsSpaces = true, Help = "Capital and small letters are different." },
        FormField.Text(Entered, "Replace by") with { KeepsSpaces = true },
        form.ChangedField(ColumnUse.Text),
        form.ColumnField(Column, "In", ColumnUse.Text),
        FormField.Check(IsWhole, "Only where it is the whole value"),
    ];

    /// <summary>Writes a replacement.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>The preview and the change.</returns>
    /// <exception cref="ArgumentException">No text is entered.</exception>
    private static GuideScript Replace(GuideForm form, FormValues values)
    {
        var searched = values.Text(Searched);
        if (searched.Length == 0)
        {
            throw new ArgumentException("Enter the text to find.");
        }

        var column = form.Value(values, Column);
        var (text, other) = (form.Literal(searched), form.Literal(values.Text(Entered)));
        var isWhole = values.Flag(IsWhole);
        var exact = Exact(form, column);

        // The text of a column that keeps the letters of one code page would lose those of others in another collation.
        var national = $"CAST({column} AS nvarchar(max)) COLLATE Latin1_General_BIN2";
        var condition = form.Source.Flavor switch
        {
            _ when isWhole => $"{exact} = {Exact(form, text)}",
            SqlFlavor.MySql => $"instr({exact}, {Exact(form, text)}) > 0",
            SqlFlavor.Sqlite => $"instr({column}, {text}) > 0",
            SqlFlavor.SqlServer => $"CHARINDEX({text}, {national}) > 0",
            _ => $"strpos({column}, {text}) > 0",
        };
        var replaced = form.Source.Flavor switch
        {
            SqlFlavor.Native => $"array_to_string(string_split({column}, {text}), {other})",
            SqlFlavor.SqlServer => $"replace({national}, {text}, {other})",
            _ => $"replace({column}, {text}, {other})",
        };
        var meaning = $"Rows of {form.Model(values).Item.Name} with {searched} in {form.Name(values, Column)}, before and after.";
        return Change(form, values, meaning, isWhole ? other : replaced, condition);
    }

    /// <summary>Writes a text so that comparisons notice capital letters and spaces, which some servers ignore unless they compare bytes.</summary>
    /// <param name="form">Form.</param>
    /// <param name="text">SQL expression.</param>
    /// <returns>The SQL expression.</returns>
    private static string Exact(GuideForm form, string text) => form.Source.Flavor switch
    {
        SqlFlavor.MySql => $"CAST({text} AS BINARY)",
        SqlFlavor.SqlServer => $"CAST(CAST({text} AS nvarchar(max)) AS varbinary(max))",
        _ => text,
    };

    /// <summary>Writes the condition that finds other values than the new one.</summary>
    /// <param name="form">Form.</param>
    /// <param name="column">Changed column.</param>
    /// <param name="value">SQL expression with the new value.</param>
    /// <returns>The SQL condition. Documents and nested values are compared as texts, because servers have no comparison for some of them.</returns>
    private static string Different(GuideForm form, ColumnModel column, string value)
    {
        var name = form.Read(column.Name);
        return form.Source.Format(column).Kind switch
        {
            ValueKind.Text => $"{Exact(form, name)} <> {Exact(form, value)}",
            ValueKind.Json when form.Source.Flavor is SqlFlavor.PostgreSql => $"CAST({name} AS jsonb) <> CAST({value} AS jsonb)",
            ValueKind.Json or ValueKind.Nested or ValueKind.Converted => $"{form.Parts.Text(name)} <> {form.Parts.Text(value)}",
            _ => $"{name} <> {value}",
        };
    }

    /// <summary>Writes a calculated number as the column stores it, so that the preview shows the final value.</summary>
    /// <param name="form">Form.</param>
    /// <param name="column">Changed column.</param>
    /// <param name="value">SQL expression.</param>
    /// <returns>The SQL expression. SQLite stores every number as it is.</returns>
    private static string Stored(GuideForm form, ColumnModel column, string value)
    {
        var format = form.Source.Format(column);
        return (form.Source.Flavor, format.Kind) switch
        {
            (SqlFlavor.Sqlite, _) => value,
            (SqlFlavor.MySql, ValueKind.Integer or ValueKind.Number) => $"round({value}, {SqlParts.Whole(format.Kind is ValueKind.Integer ? 0 : format.Scale)})",
            (_, ValueKind.Integer or ValueKind.Number) => $"CAST({value} AS {column.Type})",
            _ => value,
        };
    }

    /// <summary>Describes the choices of a change.</summary>
    /// <param name="form">Form.</param>
    /// <returns>The fields.</returns>
    private static FormField[] SetFields(GuideForm form) =>
    [
        form.ChangedField(ColumnUse.Any),
        FormField.Choice(Column, "Change") with { DependsOn = [GuideForm.Table], IsRequired = true, Load = (values, _) => Task.FromResult<IReadOnlyList<FormChoice>>(Changeable(form, values)) },
        FormField.Choice(How, "How") with { DependsOn = [GuideForm.Table, Column], Load = (values, _) => Task.FromResult<IReadOnlyList<FormChoice>>(Changes(form, values)) },
        FormField.Text(Entered, "Value") with { IsVisible = static values => NeedsValue(values.Text(How)), Hint = values => TaskFields.WritingHint(form, values, Column) },
        .. new RowCondition(form).Fields(),
    ];

    /// <summary>Lists the columns that can be changed, keys last.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>Choices.</returns>
    private static List<FormChoice> Changeable(GuideForm form, FormValues values)
    {
        var choices = new List<FormChoice>();
        foreach (var column in values.Choice<TableModel>(GuideForm.Table)?.Columns ?? [])
        {
            if (column is { IsWritten: false, IsIdentity: false } && ColumnFit.IsUsable(form.Source, column) && !SqlList.Contains(form.Model(values).RowKey, column.Name))
            {
                choices.Insert(ColumnFit.IsReference(column.Name) ? choices.Count : choices.Count - References(choices), new(column.Name, column.Name, column.Type.ToLowerInvariant()));
            }
        }

        return choices;
    }

    /// <summary>Counts the references at the end of the choices.</summary>
    /// <param name="choices">Choices.</param>
    /// <returns>The number of references.</returns>
    private static int References(List<FormChoice> choices)
    {
        var count = 0;
        foreach (var choice in choices)
        {
            count += ColumnFit.IsReference(choice.Text) ? 1 : 0;
        }

        return count;
    }

    /// <summary>Lists the changes that suit the column.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>Choices.</returns>
    private static List<FormChoice> Changes(GuideForm form, FormValues values)
    {
        var choices = new List<FormChoice> { new("set to a value", string.Empty) };
        if (Find(form, values) is not { } column)
        {
            return choices;
        }

        if (QuestionColumns.IsNumber(form.Source.Format(column).Kind))
        {
            choices.AddRange([new("multiply by", Multiplied), new("add", Added)]);
        }

        if (IsText(form, values))
        {
            choices.AddRange([new("remove spaces at both ends", Trimmed), new("capital letters", "upper"), new("small letters", "lower")]);
        }

        if (!column.Required)
        {
            choices.Add(new("remove the value", Nothing));
        }

        return choices;
    }

    /// <summary>Reports whether a change needs a value.</summary>
    /// <param name="how">Change.</param>
    /// <returns>Whether to show the input.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool NeedsValue(string how) => how is "" or Multiplied or Added;

    /// <summary>Writes a change of many values.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>The preview and the change.</returns>
    /// <exception cref="ArgumentException">No value is entered.</exception>
    private static GuideScript Set(GuideForm form, FormValues values)
    {
        var column = form.Value(values, Column);
        var how = values.Text(How);

        // Rows that already have the new value do not change.
        string value;
        string different;
        switch (how)
        {
            case Nothing or Multiplied or Added:
            {
                value = how is Nothing ? "NULL" : $"{column} {how} {Factor(values)}";
                different = $"{column} IS NOT NULL";
                break;
            }

            case "":
            {
                value = New(form, values);
                different = $"({column} IS NULL OR {Different(form, form.Definition(values, Column), value)})";
                break;
            }

            default:
            {
                value = $"{how}({column})";
                different = $"{Exact(form, column)} <> {Exact(form, value)}";
                break;
            }
        }

        var condition = new RowCondition(form);
        var some = condition.Write(values);
        var meaning = $"Rows of {form.Model(values).Item.Name}{condition.Describe(values)}, before and after.";
        return Change(form, values, meaning, value, some.Length == 0 ? different : $"({some}) AND {different}", how is Multiplied or Added);
    }

    /// <summary>Reads a factor or summand.</summary>
    /// <param name="values">Values.</param>
    /// <returns>The SQL literal.</returns>
    /// <exception cref="ArgumentException">The text is not a number.</exception>
    private static string Factor(FormValues values) => decimal.TryParse(values.Text(Entered), NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
        ? $"({SqlParts.Number(number)})"
        : throw new ArgumentException("Enter a number with a point for decimals.");

    /// <summary>Writes the preview, the number of rows and the change of one column.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <param name="meaning">Description.</param>
    /// <param name="value">SQL expression with the new value.</param>
    /// <param name="condition">SQL condition for the changed rows.</param>
    /// <param name="isCalculated">Whether the new value is the result of a calculation, which the column can round.</param>
    /// <returns>The preview and the change.</returns>
    private static GuideScript Change(GuideForm form, FormValues values, string meaning, string value, string condition, bool isCalculated = false)
    {
        var table = form.Model(values);
        var name = form.Name(values, Column);
        var column = form.Read(name);
        var from = form.From(values);
        var others = new List<string>();
        foreach (var other in table.Columns)
        {
            if (other.Name != name)
            {
                others.Add($", {form.Read(other.Name)}");
            }
        }

        var shown = isCalculated ? Stored(form, form.Definition(values, Column), value) : value;
        var sql = $"SELECT {column}{form.As($"{name} before")}, {shown}{form.As($"{name} after")}{string.Concat(others)}\nFROM {from}\nWHERE {condition}";
        return new(meaning, sql)
        {
            CanBeView = false,
            Reads = [table],
            Change = new(table, "Change", [$"UPDATE {from}\nSET {column} = {value}\nWHERE {condition}"]) { Count = $"SELECT count(*) AS n FROM {from} WHERE {condition}" },
        };
    }
}
