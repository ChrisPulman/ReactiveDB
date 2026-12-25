// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Features.Guides;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Data.Guides;

namespace ReactiveDB.UI.Tests.Features.Guides;

/// <summary>Applies the tasks that write to every source that offers them.</summary>
public sealed class ChangeTaskTests
{
    /// <summary>Description of a change.</summary>
    private const string Description = "Test";

    /// <summary>Number of times that a refused change is tried, and number of the tables that stay.</summary>
    private const int Attempts = 2;

    /// <summary>The preview, the number of rows and the change agree, and ReactiveDB can undo the change.</summary>
    /// <param name="adapter">Source.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(GuideSources), nameof(GuideSources.All))]
    public async Task ChangesAreRight(string adapter)
    {
        var problems = new List<string>();
        foreach (var sample in ChangeCases.All)
        {
            try
            {
                if (await CheckAsync(adapter, sample) is { Length: > 0 } problem)
                {
                    problems.Add($"{sample.Text}\n  {problem}");
                }
            }
            catch (Exception error)
            {
                problems.Add($"{sample.Text}\n  failed: {error.Message}");
            }
        }

        await Assert.That(string.Join('\n', problems)).IsEmpty();
    }

    /// <summary>A second removal of old rows adds them to the table of the first one.</summary>
    /// <param name="adapter">Source.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(GuideSources), nameof(GuideSources.All))]
    public async Task ArchivesGrow(string adapter)
    {
        const string late = "remove-old: table=members; order=joined; archive=yes; age=";
        await using var shop = await GuideShop.OpenAsync(adapter, ChangeCases.Script);
        const int middle = 2002;
        var limit = DateTime.Today.Year - middle;
        foreach (var age in new[] { limit, 1 })
        {
            var sample = new GuideCase($"{late}{age}", string.Empty);
            var script = await GuideAnswers.WriteAsync(shop, sample.Task, sample.Chosen);
            _ = await ChangeRunner.ApplyAsync(shop.Session, script.Change!, Description, CancellationToken.None);
            await shop.ReloadAsync();
        }

        await Assert.That(await shop.RunAsync("SELECT id, name FROM members_archive ORDER BY id")).IsEqualTo("1|Ann;2|Bo");
    }

    /// <summary>A refused removal leaves neither changed rows nor a new empty table, so that it can be repeated.</summary>
    /// <param name="adapter">Source.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(GuideSources), nameof(GuideSources.All))]
    public async Task RefusedArchivesLeaveNothing(string adapter)
    {
        const string script = """
            CREATE TABLE visits (id INTEGER PRIMARY KEY, day MOMENT);
            INSERT INTO visits VALUES (1, '2001-05-01 10:00:00'), (2, '2002-05-01 10:00:00');
            CREATE TABLE notes (id INTEGER PRIMARY KEY, visit_id INTEGER, FOREIGN KEY (visit_id) REFERENCES visits(id));
            INSERT INTO notes VALUES (1, 1);
            """;
        await using var shop = await GuideShop.OpenAsync(adapter, script);
        for (var attempt = 1; attempt <= Attempts; attempt++)
        {
            var change = (await GuideAnswers.WriteAsync(shop, "remove-old", "table=visits; order=day; archive=yes")).Change!;
            var error = await Assert.That(async () => await ChangeRunner.ApplyAsync(shop.Session, change, Description, CancellationToken.None)).Throws<Exception>();
            await Assert.That(ErrorText.For(error!)).DoesNotContain("exist").Because($"attempt {attempt}");
        }

        await shop.ReloadAsync();
        await Assert.That(shop.Database.Count).IsEqualTo(Attempts);
        await Assert.That(await shop.RunAsync("SELECT id FROM visits ORDER BY id")).IsEqualTo("1;2");
    }

    /// <summary>Applies one task to new tables.</summary>
    /// <param name="adapter">Source.</param>
    /// <param name="sample">Task.</param>
    /// <returns>What is wrong, or an empty string.</returns>
    private static async Task<string> CheckAsync(string adapter, ChangeCase sample)
    {
        await using var shop = await GuideShop.OpenAsync(adapter, ChangeCases.Script);
        var task = GuideCatalog.Find(sample.Case.Task)!;
        if ((sample.Flavors & task.Flavors & shop.Source.Flavor) == 0)
        {
            return string.Empty;
        }

        var script = await GuideAnswers.WriteAsync(shop, task.Id, sample.Case.Chosen);
        var preview = await shop.RunAsync(script.Query);
        var change = script.Change!;
        if (!change.IsDesign)
        {
            var count = await ChangeRunner.CountAsync(shop.Session, change, CancellationToken.None);
            var shown = preview.Length == 0 ? 0 : preview.Split(';').Length;
            if (count != sample.Count || shown != sample.Count)
            {
                return $"counted {count} rows and showed {shown} instead of {sample.Count}";
            }
        }

        var before = sample.IsUndone && change.Receiver is null ? await shop.RunAsync(ServerSql.For(adapter, sample.Read)) : string.Empty;
        _ = await ChangeRunner.ApplyAsync(shop.Session, change, Description, CancellationToken.None);
        var after = sample.Case.Cut(await shop.RunAsync(ServerSql.For(adapter, sample.Read)));
        return after == sample.After ? await UndoAsync(shop, sample, change, before) : $"left {after}\n  instead of {sample.After}\n  {change.Sql}";
    }

    /// <summary>Undoes a change of ReactiveDB.</summary>
    /// <param name="shop">Source.</param>
    /// <param name="sample">Task.</param>
    /// <param name="change">Change.</param>
    /// <param name="before">Rows before the change.</param>
    /// <returns>What is wrong, or an empty string.</returns>
    private static async Task<string> UndoAsync(GuideShop shop, ChangeCase sample, GuideChange change, string before)
    {
        if (!sample.IsUndone || sample.Count == 0 || shop.Session is not NativeSession native)
        {
            return string.Empty;
        }

        _ = await native.Undo.UndoAsync(native.Undo.Entries.Value[0], CancellationToken.None);
        if (change.Receiver is not null)
        {
            var rows = await shop.RunAsync("SELECT count(*) FROM members UNION ALL SELECT count(*) FROM members_archive");
            return rows == "5;0" ? string.Empty : $"was undone to {rows}";
        }

        var restored = await shop.RunAsync(sample.Read);
        return restored == before ? string.Empty : $"was undone to {restored}";
    }
}
