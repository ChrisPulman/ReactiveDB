// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Features.Guides;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Guides;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Guides;

namespace ReactiveDB.UI.Features;

/// <summary>Answers questions and performs common tasks without SQL.</summary>
internal sealed class GuidesFeature
{
    /// <summary>Page kind of questions.</summary>
    private const string QuestionKind = "question";

    /// <summary>Page kind of tasks.</summary>
    private const string TaskKind = "task";

    /// <summary>Page kind of the search for a value.</summary>
    private const string FindKind = "find-value";

    /// <summary>Page kind of the list of tasks.</summary>
    private const string ListKind = "tasks";

    /// <summary>Position before the command that opens an editor.</summary>
    private const int First = -5;

    /// <summary>Shared parts of the application.</summary>
    private readonly AppShell _shell;

    /// <summary>Saved questions.</summary>
    private readonly QuestionStore _store;

    /// <summary>Number of new questions.</summary>
    private int _number;

    /// <summary>Initializes a new instance of the <see cref="GuidesFeature"/> class.</summary>
    /// <param name="shell">Application.</param>
    private GuidesFeature(AppShell shell)
    {
        _shell = shell;
        _store = new(shell.Settings.Folder);
    }

    /// <summary>Registers the commands.</summary>
    /// <param name="shell">Application.</param>
    internal static void Register(AppShell shell)
    {
        var feature = new GuidesFeature(shell);
        shell.ResultPanes.Add(new(MapPane.Title, MapPane.Applies, MapPane.Create) { Update = static (view, context) => ((MapPane)view).Update(context) });
        shell.Commands.Register(
            new AppCommand("ask-question", "Ask a question", CommandGroup.Query, target => feature.Ask(target.Source, target.Relation))
            {
                IsMain = true,
                Tip = "Combine tables, totals and conditions without writing SQL",
                Gesture = new(Key.Q, KeyModifiers.Control | KeyModifiers.Shift),
                Order = First,
                NeedsSource = true,
                Applies = static target => target.Session is null || GuideSource.Of(target.Session) is not null,
                Places = CommandPlaces.SourceMenu | CommandPlaces.RelationMenu,
                Roles = StartRoles.Ask,
            },
            new AppCommand("guided-tasks", TaskListPage.Name, CommandGroup.Query, target => feature.ShowTasks(target.Source, target.Relation))
            {
                IsMain = true,
                Tip = "Choose a task, such as a running total or finding duplicates, and only select the columns",
                Gesture = new(Key.G, KeyModifiers.Control | KeyModifiers.Shift),
                Order = First,
                NeedsSource = true,
                Applies = static target => target.Session is null || GuideSource.Of(target.Session) is not null,
                Places = CommandPlaces.SourceMenu | CommandPlaces.RelationMenu,
                Roles = StartRoles.Ask,
            },
            new AppCommand("find-value", FindValuePage.Name, CommandGroup.Query, target => feature.FindAsync(target.Source))
            {
                Tip = "Search every column of every table for a text or number",
                Order = First,
                NeedsSource = true,
                Applies = static target => target.Session is null || GuideSource.Of(target.Session) is not null,
                Places = CommandPlaces.SourceMenu,
            },
            new AppCommand("open-question", "Open saved question…", CommandGroup.Query, target => feature.OpenSavedAsync(target.Source))
            {
                Tip = "Continue with a question that you saved",
                Order = First,
                NeedsSource = true,
                Applies = target => feature._store.Items.Length != 0 && (target.Session is null || GuideSource.Of(target.Session) is not null),
                Requirement = "Save a question first.",
                Places = CommandPlaces.SourceMenu,
            });
    }

    /// <summary>Opens a new question.</summary>
    /// <param name="session">Source.</param>
    /// <param name="relation">Table or view to start with, or null.</param>
    /// <returns>Completion after the tables were read.</returns>
    private Task Ask(IDataSession session, CatalogItem? relation)
    {
        _number++;
        var page = Open(session, $"{QuestionKind}|{_number}", null);
        return relation is null ? page.Ready : page.StartAsync(relation);
    }

    /// <summary>Creates or activates a page.</summary>
    /// <param name="session">Source.</param>
    /// <param name="key">Page identity.</param>
    /// <param name="saved">Saved question, or null.</param>
    /// <returns>The page.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private QuestionPage Open(IDataSession session, string key, SavedQuestion? saved) =>
        _shell.Pages.Open(key, () => QuestionPage.Create(_shell, GuideSource.Of(session)!, _store, key, saved), session);

    /// <summary>Lists the tasks of a source.</summary>
    /// <param name="session">Source.</param>
    /// <param name="relation">Table or view for the tasks, or null.</param>
    /// <returns>Completion of the command.</returns>
    private Task ShowTasks(IDataSession session, CatalogItem? relation)
    {
        var source = GuideSource.Of(session)!;
        var key = PageKey.Of(ListKind, session, relation);
        _shell.Pages.Open(key, () => new TaskListPage(session, key, relation, () => Entries(source, relation)), session).Restart();
        return Task.CompletedTask;
    }

    /// <summary>Lists what a source can answer or perform, saved questions first.</summary>
    /// <param name="source">Source.</param>
    /// <param name="relation">Table or view to start with, or null.</param>
    /// <returns>The entries.</returns>
    private List<GuideEntry> Entries(GuideSource source, CatalogItem? relation)
    {
        var entries = new List<GuideEntry>
        {
            new(Icons.Table, "Ask a question", "Combine tables, conditions and totals step by step.", "Questions", () => _ = Ask(source.Session, relation))
            {
                Words = "query builder select join filter group report",
            },
            new(Icons.Search, FindValuePage.Name, FindValuePage.Description, "Questions", () => _ = FindAsync(source.Session)) { Words = "search everywhere lookup which table contains" },
        };
        foreach (var saved in _store.Items)
        {
            if (!saved.IsFor(source.Session))
            {
                continue;
            }

            var entry = new GuideEntry(Icons.Page, saved.Name, QuestionText.Describe(saved.Question), "Saved questions", () => OpenSaved(source.Session, saved));
            entries.Add(entry with { Delete = () => _ = DeleteAsync(saved, entry.Key) });
        }

        foreach (var task in GuideCatalog.For(source))
        {
            entries.Add(new(GuideTopics.Icon(task.Topic), task.Title, task.Description, GuideTopics.Name(task.Topic), () => Perform(source, task, relation)) { Words = task.Words });
        }

        return entries;
    }

    /// <summary>Opens the search for a value.</summary>
    /// <param name="session">Source.</param>
    /// <returns>Completion of the command.</returns>
    private Task FindAsync(IDataSession session)
    {
        var key = PageKey.Of(FindKind, session);
        _ = _shell.Pages.Open(key, () => FindValuePage.Create(_shell, GuideSource.Of(session)!, key), session);
        return Task.CompletedTask;
    }

    /// <summary>Opens a task.</summary>
    /// <param name="source">Source.</param>
    /// <param name="task">Task.</param>
    /// <param name="relation">Table or view to start with, or null.</param>
    private void Perform(GuideSource source, GuideTask task, CatalogItem? relation)
    {
        var key = $"{PageKey.Of(TaskKind, source.Session, relation)}|{task.Id}";
        _ = _shell.Pages.Open(key, () => TaskPage.Create(_shell, source, task, key, relation), source.Session);
    }

    /// <summary>Deletes a saved question after the user has agreed.</summary>
    /// <param name="saved">Question.</param>
    /// <param name="entry">What identifies its entry in the lists of tasks.</param>
    /// <returns>Completion of the dialog.</returns>
    private async Task DeleteAsync(SavedQuestion saved, object entry)
    {
        if (!await _shell.Dialogs.ConfirmAsync($"Delete the question {saved.Name}?", "The data and views made from the question stay.", "Delete question", true))
        {
            return;
        }

        object? deleted = null;
        try
        {
            await _store.RemoveAsync(saved.Name);
            deleted = entry;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            _shell.Work.Report(error);
        }

        foreach (var page in _shell.Pages.Items)
        {
            (page as TaskListPage)?.Refresh(deleted);
        }
    }

    /// <summary>Asks which saved question to open.</summary>
    /// <param name="session">Source.</param>
    /// <returns>Completion of the dialog.</returns>
    private async Task OpenSavedAsync(IDataSession session)
    {
        const string name = "question";
        var choices = new List<FormChoice>();
        foreach (var item in _store.Items)
        {
            choices.Insert(item.IsFor(session) ? 0 : choices.Count, new(item.Name, item, item.Source));
        }

        var question = FormField.Choice(name, "Question", [.. choices]) with { IsRequired = true, Help = $"The question is answered with the tables of {session.Name}." };
        if (await FormDialog.ShowAsync(_shell, new("Open saved question", "Open", [question])) is { } values && values.Choice<SavedQuestion>(name) is { } saved)
        {
            OpenSaved(session, saved);
        }
    }

    /// <summary>Opens a saved question once.</summary>
    /// <param name="session">Source.</param>
    /// <param name="saved">Question.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void OpenSaved(IDataSession session, SavedQuestion saved) => _ = Open(session, $"{PageKey.Of(QuestionKind, session)}|{saved.Name}", saved);
}
