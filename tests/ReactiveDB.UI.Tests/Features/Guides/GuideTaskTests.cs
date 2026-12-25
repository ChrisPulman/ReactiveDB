// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Features.Guides;
using ReactiveDB.UI.Tests.Data.Guides;

namespace ReactiveDB.UI.Tests.Features.Guides;

/// <summary>Runs the SQL of every task against every source that offers it.</summary>
public sealed class GuideTaskTests
{
    /// <summary>Every task works with its first suggestions, so that a user sees an answer at once.</summary>
    /// <param name="adapter">Source.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(GuideSources), nameof(GuideSources.All))]
    public async Task FirstSuggestionsWork(string adapter)
    {
        await using var shop = await GuideShop.OpenAsync(adapter);
        var problems = new List<string>();
        foreach (var task in GuideCatalog.For(shop.Source))
        {
            try
            {
                _ = await GuideAnswers.AskAsync(shop, task.Id);
            }
            catch (ArgumentException error) when (task.Changes)
            {
                // A task that writes can ask for a value that only the user knows.
                await Assert.That(error.Message).StartsWith("E");
            }
            catch (Exception error)
            {
                problems.Add($"{task.Id}: {error.Message}");
            }
        }

        await Assert.That(string.Join('\n', problems)).IsEmpty();
    }

    /// <summary>Data files answer the same tasks and questions as tables, but nothing that changes rows is offered.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FilesAnswerTasks()
    {
        using var directory = new TemporaryDirectory();
        await using var shop = await GuideShop.OpenFilesAsync(directory.Path);
        await Assert.That(shop.Source.CanSaveView).IsFalse();
        var problems = new List<string>();
        foreach (var task in GuideCatalog.For(shop.Source))
        {
            await Assert.That(task.Changes).IsFalse().Because(task.Id);
            try
            {
                _ = await GuideAnswers.AskAsync(shop, task.Id);
            }
            catch (Exception error)
            {
                problems.Add($"{task.Id}: {error.Message}");
            }
        }

        // The files have no shapes and vectors, so three tasks explain that they need another table.
        const string missing = "No table of this source suits this task.";
        await Assert.That(string.Join('\n', problems)).IsEqualTo($"points-in-area: {missing}\nalong-route: {missing}\nsimilar-rows: {missing}");
        var form = new GuideForm(shop.Source, shop.Database, null);
        await Assert.That(GuideCatalog.Find("similar-rows")!.Fields(form)[0].Help).EndsWith(" has a column with vectors.");
        const string sales = "sales";
        const string cities = "cities";
        var question = new Question([shop.Table("sales.csv", sales), shop.Table("cities.parquet", cities) with { Links = [new(new(sales, "city_id"), "id")] }])
        {
            Fields = [new("city") { Column = new(cities, "name") }, new("total") { Column = new(sales, "amount"), Total = TotalKind.Sum }],
        };
        await Assert.That(await shop.AskAsync(question)).IsEqualTo("Lisbon|70.5;Prague|13.25");
    }

    /// <summary>Every task returns the right rows, and the same ones for every source.</summary>
    /// <param name="adapter">Source.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(GuideSources), nameof(GuideSources.All))]
    public async Task AnswersAreRight(string adapter)
    {
        await using var shop = await GuideShop.OpenAsync(adapter);
        var problems = new List<string>();
        foreach (var sample in GuideCases.All)
        {
            if ((sample.Flavors & GuideCatalog.Find(sample.Task)!.Flavors & shop.Source.Flavor) == 0)
            {
                continue;
            }

            try
            {
                var rows = sample.Cut(await GuideAnswers.AskAsync(shop, sample.Task, sample.Chosen));
                if (rows != sample.Expected)
                {
                    problems.Add($"{sample.Text}\n  returned {rows}\n  expected {sample.Expected}");
                }
            }
            catch (Exception error)
            {
                problems.Add($"{sample.Text}\n  failed: {error.Message}");
            }
        }

        await Assert.That(string.Join('\n', problems)).IsEmpty();
    }

    /// <summary>A sample has the wanted size.</summary>
    /// <param name="adapter">Source.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(GuideSources), nameof(GuideSources.All))]
    public async Task SamplesHaveTheWantedSize(string adapter)
    {
        const int size = 4;
        await using var shop = await GuideShop.OpenAsync(adapter);
        var rows = await GuideAnswers.AskAsync(shop, "sample", "table=sales; count=4");
        await Assert.That(rows.Split(';').Length).IsEqualTo(size);
    }
}
