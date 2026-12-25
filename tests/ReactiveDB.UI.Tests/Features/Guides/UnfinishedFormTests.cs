// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Features.Guides;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Tests.Data.Guides;

namespace ReactiveDB.UI.Tests.Features.Guides;

/// <summary>Checks tasks while a form changes. The table is new for a moment while the columns still belong to the old one.</summary>
public sealed class UnfinishedFormTests
{
    /// <summary>No choice of another table and no missing choice stops the application. Each one writes SQL or explains what is missing.</summary>
    /// <param name="adapter">Source.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(GuideSources), nameof(GuideSources.All))]
    public async Task EveryStateIsExplained(string adapter)
    {
        await using var shop = await GuideShop.OpenAsync(adapter);
        var problems = new List<string>();
        foreach (var task in GuideCatalog.For(shop.Source))
        {
            var fields = task.Fields(new(shop.Source, shop.Database, null));
            var values = await GuideAnswers.FillAsync(fields, string.Empty);
            foreach (var field in fields)
            {
                foreach (var other in Others(field, values))
                {
                    Check(shop, task, With(fields, values, field.Id, other), problems, $"{task.Id}: {field.Id} = {other ?? "nothing"}");
                }
            }
        }

        await Assert.That(string.Join('\n', problems)).IsEmpty();
    }

    /// <summary>Lists the values that a field can get while the others stay.</summary>
    /// <param name="field">Field.</param>
    /// <param name="values">Suggested values.</param>
    /// <returns>Other tables and no value.</returns>
    private static IEnumerable<object?> Others(FormField field, FormValues values)
    {
        if (!field.IsInput)
        {
            yield break;
        }

        // A list with fixed choices always has a value.
        if (field.Load is not null || field.Choices is [] or [{ Result: TableModel }, ..])
        {
            yield return null;
        }

        foreach (var choice in field.Choices)
        {
            if (choice.Result is TableModel table && !ReferenceEquals(table, values.Choice<TableModel>(field.Id)))
            {
                yield return table;
            }
        }
    }

    /// <summary>Replaces one value.</summary>
    /// <param name="fields">Fields.</param>
    /// <param name="values">Values.</param>
    /// <param name="id">Field.</param>
    /// <param name="value">New value.</param>
    /// <returns>All values.</returns>
    private static FormValues With(IReadOnlyList<FormField> fields, FormValues values, string id, object? value)
    {
        var all = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var field in fields)
        {
            if (field.IsInput)
            {
                all[field.Id] = field.Id == id ? value : values[field.Id];
            }
        }

        return new(all);
    }

    /// <summary>Asks a task everything that the form asks after a change.</summary>
    /// <param name="shop">Source.</param>
    /// <param name="task">Task.</param>
    /// <param name="values">Values.</param>
    /// <param name="problems">Receives failures.</param>
    /// <param name="state">Description of the state.</param>
    private static void Check(GuideShop shop, GuideTask task, FormValues values, List<string> problems, string state)
    {
        var form = new GuideForm(shop.Source, shop.Database, null);
        try
        {
            foreach (var field in task.Fields(form))
            {
                _ = field.IsVisible?.Invoke(values);
                _ = field.Suggest?.Invoke(values);
            }
        }
        catch (Exception error)
        {
            problems.Add($"{state}: the fields failed with {error.GetType().Name}: {error.Message}");
        }

        try
        {
            _ = task.Write(form, values);
        }
        catch (ArgumentException error) when (error.GetType() == typeof(ArgumentException) && error.ParamName is null)
        {
            // The page shows this text instead of an answer.
        }
        catch (Exception error)
        {
            problems.Add($"{state}: {error.GetType().Name}: {error.Message}");
        }
    }
}
