// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Features.Guides;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Tests.Data.Guides;

namespace ReactiveDB.UI.Tests.Features.Guides;

/// <summary>Fills the forms of tasks like a user who accepts every suggestion that a test does not change, and runs the SQL.</summary>
internal static class GuideAnswers
{
    /// <summary>Performs a task that reads.</summary>
    /// <param name="shop">Source with tables.</param>
    /// <param name="id">Task.</param>
    /// <param name="chosen">Changed values, as in "table=sales; parts=status, city_id". Choices are named by their text.</param>
    /// <returns>Rows separated by semicolons and values by vertical bars.</returns>
    internal static async Task<string> AskAsync(GuideShop shop, string id, string chosen = "") => await ReadAsync(shop, await WriteAsync(shop, id, chosen));

    /// <summary>Writes the SQL of a task.</summary>
    /// <param name="shop">Source with tables.</param>
    /// <param name="id">Task.</param>
    /// <param name="chosen">Changed values.</param>
    /// <returns>The script.</returns>
    internal static async Task<GuideScript> WriteAsync(GuideShop shop, string id, string chosen = "")
    {
        var task = GuideCatalog.Find(id)!;
        var form = new GuideForm(shop.Source, shop.Database, null);
        return task.Write(form, await FillAsync(task.Fields(form), chosen));
    }

    /// <summary>Runs the query of a script.</summary>
    /// <param name="shop">Source with tables.</param>
    /// <param name="script">Script.</param>
    /// <returns>Rows separated by semicolons and values by vertical bars.</returns>
    internal static async Task<string> ReadAsync(GuideShop shop, GuideScript script)
    {
        if (script.Setup.Length != 0)
        {
            _ = await shop.Session.ExecuteAsync(script.Setup, CancellationToken.None);
        }

        try
        {
            return await shop.RunAsync(script.Query);
        }
        catch (InvalidOperationException error) when (script.Repair is { } repair && error.Message.Contains(repair.Failure, StringComparison.Ordinal))
        {
            _ = await ChangeRunner.ScriptAsync(shop.Session, repair.Sql, CancellationToken.None);
            return await shop.RunAsync(script.Query);
        }
    }

    /// <summary>Fills a form.</summary>
    /// <param name="fields">Fields.</param>
    /// <param name="chosen">Changed values.</param>
    /// <returns>The values.</returns>
    /// <exception cref="ArgumentException">A changed value belongs to no field.</exception>
    internal static async Task<FormValues> FillAsync(IReadOnlyList<FormField> fields, string chosen)
    {
        var wanted = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var part in chosen.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = part.IndexOf('=', StringComparison.Ordinal);
            wanted.Add(part[..separator], part[(separator + 1)..]);
        }

        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var field in fields)
        {
            if (!field.IsInput)
            {
                continue;
            }

            var choices = field.Load is { } load ? await load(new(values), CancellationToken.None) : field.Choices;
            values[field.Id] = wanted.Remove(field.Id, out var text) ? Read(field, choices, text) : First(field, choices, new(values));
        }

        return wanted.Count == 0 ? new(values) : throw new ArgumentException($"There is no field {string.Join(", ", wanted.Keys)}.");
    }

    /// <summary>Gets the suggested value of a field.</summary>
    /// <param name="field">Field.</param>
    /// <param name="choices">Offered values.</param>
    /// <param name="values">Values of the earlier fields.</param>
    /// <returns>The value.</returns>
    private static object? First(FormField field, IReadOnlyList<FormChoice> choices, FormValues values)
    {
        if (field.Kind is FieldKind.Columns)
        {
            return Checked(choices);
        }

        if (field.Kind is not FieldKind.Choice)
        {
            return Suggested(field, values);
        }

        foreach (var choice in choices)
        {
            if (Equals(choice.Result, field.Default))
            {
                return choice.Result;
            }
        }

        return choices.Count == 0 ? null : choices[0].Result;
    }

    /// <summary>Gets the suggested text or number of a field.</summary>
    /// <param name="field">Field.</param>
    /// <param name="values">Values of the earlier fields.</param>
    /// <returns>The value. A text that only the user can know is replaced by a letter.</returns>
    private static object? Suggested(FormField field, FormValues values)
    {
        var value = field.Suggest?.Invoke(values) ?? field.Default;
        return field is { IsRequired: true, Kind: FieldKind.Text } && string.IsNullOrEmpty(value?.ToString()) ? "a" : value;
    }

    /// <summary>Lists the columns that are selected at first.</summary>
    /// <param name="choices">Choices.</param>
    /// <returns>Names.</returns>
    private static List<string> Checked(IReadOnlyList<FormChoice> choices)
    {
        var names = new List<string>();
        foreach (var choice in choices)
        {
            if (choice.IsChecked)
            {
                names.Add(choice.Text);
            }
        }

        return names;
    }

    /// <summary>Reads a changed value.</summary>
    /// <param name="field">Field.</param>
    /// <param name="choices">Offered values.</param>
    /// <param name="text">Text of the test.</param>
    /// <returns>The value.</returns>
    /// <exception cref="InvalidOperationException">The value is not offered.</exception>
    private static object? Read(FormField field, IReadOnlyList<FormChoice> choices, string text)
    {
        if (field.Kind is FieldKind.Choice)
        {
            foreach (var choice in choices)
            {
                if (choice.Text == text)
                {
                    return choice.Result;
                }
            }

            throw new InvalidOperationException($"{field.Id} does not offer {text}, but {string.Join(", ", choices)}.");
        }

        return field.Kind switch
        {
            FieldKind.Columns => text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries),
            FieldKind.Number => text.Length == 0 ? null : decimal.Parse(text, CultureInfo.InvariantCulture),
            FieldKind.Check => text == "yes",
            _ => text,
        };
    }
}
