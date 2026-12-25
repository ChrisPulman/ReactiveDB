// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Stored;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views;
using ReactiveUI.Primitives;

namespace ReactiveDB.UI.Features.Queries;

/// <summary>Remembers the scripts that were run and opens them again.</summary>
/// <param name="shell">Application.</param>
/// <param name="pages">Opens editors.</param>
/// <param name="list">The scripts, newest first.</param>
internal sealed class QueryHistory(AppShell shell, QueryPages pages, StoredList<HistoryEntry> list)
{
    /// <summary>Name of one entry.</summary>
    private const string Unit = "script";

    /// <summary>Kept instead of a failure when the user stopped a script.</summary>
    private const string Canceled = "Canceled";

    /// <summary>Format of the time of a script.</summary>
    private const string TimeFormat = "yyyy-MM-dd HH:mm";

    /// <summary>Words that come with secrets. Scripts that change something and contain them are not kept.</summary>
    private static readonly string[] Secrets = ["PASSWORD", "IDENTIFIED", "SECRET", "CREDENTIAL", "TOKEN"];

    /// <summary>Remembers a script that ended.</summary>
    /// <param name="page">Editor.</param>
    /// <param name="run">Execution.</param>
    internal void Add(QueryPage page, QueryRun run)
    {
        // Opening a table from the explorer, following changes and the buttons of a transaction are not scripts of the user.
        var isWritten = page.Query is { IsRepeating: false, IsWritten: true } && (page.Item is null || !page.Query.Editor.Buffer.IsSaved);
        if (!shell.Settings.State.Value.KeepHistory || !isWritten || !CanKeep(page.Query.LastSql))
        {
            return;
        }

        var failure = run.Phase.Value switch
        {
            RunPhase.Canceled => Canceled,
            RunPhase.Failed => run.Error,
            _ => null,
        };
        var start = TimeProvider.System.GetUtcNow() - run.Elapsed;
        var entry = new HistoryEntry(page.Session.Location, page.Session.Name, page.Query.LastSql, start, run.Elapsed, run.Rows?.Count ?? run.Affected, failure);
        _ = list.UpdateAsync(entries => HistoryLimits.Add(entries, entry));
    }

    /// <summary>Shows the scripts and opens the selected one in a new editor.</summary>
    /// <param name="target">Source and page.</param>
    /// <returns>Completion of the dialog.</returns>
    internal async Task ShowAsync(CommandTarget target)
    {
        using var view = SearchView<HistoryEntry>.Create(
            new("Search the history", "SQL, source or error", "Executed scripts", Unit, "No script was found. The history starts with the next script that you run."),
            KeyOf,
            static (entry, text) => Matches(entry, text) ? 0 : SearchView<HistoryEntry>.NoMatch,
            CreateRow,
            Explain);
        var one = new CheckBox { Content = Build.Text(target.Session is null ? "Only the selected source" : $"Only {target.Session.Name}"), IsEnabled = target.Session is not null };
        one.IsCheckedChanged += (_, _) => view.Offer(Of(Source()));
        var options = new WrapPanel { ItemSpacing = Build.Gap + Build.Gap };
        options.Children.AddRange([one, CreateSwitch()]);
        var body = new StackPanel { Spacing = Build.Gap };
        body.Children.AddRange([options, view]);
        Fill();
        var remove = Build.Action("Remove", "Remove the selected script from the history", () => _ = RemoveAsync(view.Selected, view.Leave));
        var clear = Build.Action("Clear…", "Remove every script of this list", () => _ = ClearAsync(Source()));
        using var changes = list.Changed.Subscribe(_ => Dispatcher.UIThread.Post(Fill));
        var opened = await shell.Dialogs.ShowAsync(
            "Query history",
            body,
            "Open in editor",
            static (_, _) => Task.CompletedTask,
            new() { IsWide = true, Start = view.FocusSearch, Ready = view.IsSelected, Extra = [remove, clear] });
        if (opened && view.Selected is { } selected)
        {
            await OpenAsync(selected, target);
        }

        void Fill() => view.Show(Of(Source()));

        IDataSession? Source() => one.IsChecked is true ? target.Session : null;
    }

    /// <summary>Identifies a script. One that is run again replaces its last entry.</summary>
    /// <param name="entry">Script.</param>
    /// <returns>What stays the same.</returns>
    private static object KeyOf(HistoryEntry entry) => (entry.Location, entry.Sql);

    /// <summary>Finds the words of a search in a script.</summary>
    /// <param name="entry">Script.</param>
    /// <param name="text">Searched words.</param>
    /// <returns>Whether every word occurs.</returns>
    private static bool Matches(HistoryEntry entry, string text)
    {
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var isFound = entry.Sql.Contains(word, StringComparison.OrdinalIgnoreCase)
                || entry.Source.Contains(word, StringComparison.OrdinalIgnoreCase)
                || entry.Failure?.Contains(word, StringComparison.OrdinalIgnoreCase) is true;
            if (!isFound)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Reports whether a script is kept. Long ones and those with a secret are not.</summary>
    /// <param name="sql">Script.</param>
    /// <returns>Whether it is kept.</returns>
    private static bool CanKeep(string sql)
    {
        if (sql.Length is 0 or > HistoryLimits.Length)
        {
            return false;
        }

        if (SqlScript.IsReadOnly(sql))
        {
            return true;
        }

        foreach (var secret in Secrets)
        {
            if (sql.Contains(secret, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Writes the local time of a script.</summary>
    /// <param name="entry">Script.</param>
    /// <returns>Date and time.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string TimeOf(HistoryEntry entry) => entry.Time.ToLocalTime().ToString(TimeFormat, CultureInfo.InvariantCulture);

    /// <summary>Creates the line of a script.</summary>
    /// <param name="entry">Script.</param>
    /// <returns>The line.</returns>
    private static StackPanel CreateRow(HistoryEntry entry)
    {
        var line = CodeSample.Line(entry.Sql);
        var sql = Build.Label(line);
        sql.FontFamily = Build.Monospace;
        sql.TextTrimming = TextTrimming.CharacterEllipsis;
        var (outcome, color) = entry.Failure switch
        {
            null => (StatusText.Rows(entry.Rows), Palette.Muted),
            Canceled => ("canceled", Palette.Muted),
            _ => ("failed", Palette.Danger),
        };
        var facts = $"{TimeOf(entry)} · {outcome}";
        var details = Build.Label(facts, color);
        details.TextTrimming = TextTrimming.CharacterEllipsis;
        var row = new StackPanel();
        row.Children.AddRange([sql, details]);
        AutomationProperties.SetName(row, $"{line}, {facts}");
        return row;
    }

    /// <summary>Explains a script.</summary>
    /// <param name="entry">Script.</param>
    /// <returns>The texts.</returns>
    private static List<Control> Explain(HistoryEntry entry)
    {
        List<Control> details = [Build.Text($"{entry.Source} · {TimeOf(entry)} · {StatusText.Duration(entry.Duration)} · {StatusText.Rows(entry.Rows)}", Palette.Muted)];
        if (entry.Failure is { } failure)
        {
            details.Add(Build.Text(failure, Palette.Danger));
        }

        details.Add(CodeSample.Create(entry.Sql));
        return details;
    }

    /// <summary>Removes scripts from a list.</summary>
    /// <param name="entries">Every script.</param>
    /// <param name="removed">Scripts to remove.</param>
    /// <returns>The others.</returns>
    private static List<HistoryEntry> Without(IReadOnlyList<HistoryEntry> entries, IReadOnlyList<HistoryEntry> removed)
    {
        var known = new HashSet<HistoryEntry>(removed);
        var kept = new List<HistoryEntry>(entries.Count);
        foreach (var entry in entries)
        {
            if (!known.Contains(entry))
            {
                kept.Add(entry);
            }
        }

        return kept;
    }

    /// <summary>Lists the scripts of a source.</summary>
    /// <param name="session">Source, or null for every script.</param>
    /// <returns>The scripts, newest first.</returns>
    private IReadOnlyList<HistoryEntry> Of(IDataSession? session)
    {
        if (session is null)
        {
            return list.Items;
        }

        var entries = new List<HistoryEntry>();
        foreach (var entry in list.Items)
        {
            if (ScriptSource.Is(session, entry.Location, entry.Source))
            {
                entries.Add(entry);
            }
        }

        return entries;
    }

    /// <summary>Creates the switch for keeping a history.</summary>
    /// <returns>The input.</returns>
    private CheckBox CreateSwitch()
    {
        var keep = new CheckBox { Content = "Keep a history", IsChecked = shell.Settings.State.Value.KeepHistory };
        ToolTip.SetTip(keep, $"Keeps up to {StatusText.Count(HistoryLimits.Entries, Unit)} on this computer. Scripts that set passwords are never kept.");
        keep.IsCheckedChanged += (_, _) => shell.Settings.Update(settings => settings with { KeepHistory = keep.IsChecked is true });
        return keep;
    }

    /// <summary>Removes the selected script and goes on to the next one.</summary>
    /// <param name="entry">Script, or null.</param>
    /// <param name="leave">Selects the next script.</param>
    /// <returns>Completion of the removal.</returns>
    private Task RemoveAsync(HistoryEntry? entry, Action<HistoryEntry> leave)
    {
        if (entry is null)
        {
            return Task.CompletedTask;
        }

        leave(entry);
        return list.UpdateAsync(entries => Without(entries, [entry]));
    }

    /// <summary>Removes scripts after asking.</summary>
    /// <param name="session">Source whose scripts are removed, or null for all.</param>
    /// <returns>Completion of the removal.</returns>
    private async Task ClearAsync(IDataSession? session)
    {
        var count = StatusText.Count(Of(session).Count, Unit);
        var text = session is null ? $"This removes {count}." : $"This removes {count} of {session.Name}.";
        if (await shell.Dialogs.ConfirmAsync("Clear the query history?", $"{text} Files and saved queries stay.", "Clear history", true))
        {
            await list.UpdateAsync(entries => session is null ? [] : Without(entries, Of(session)));
        }
    }

    /// <summary>Opens a script for its own source, or for the selected one when that is closed.</summary>
    /// <param name="entry">Script.</param>
    /// <param name="target">Source and page.</param>
    /// <returns>Completion of opening.</returns>
    private async Task OpenAsync(HistoryEntry entry, CommandTarget target)
    {
        var session = ScriptSource.Find(shell.Sources, entry.Location, entry.Source) ?? target.Session ?? await SourcePicker.ChooseAsync(shell, "Open the script", shell.Sources.Items);
        if (session is null)
        {
            shell.Work.Report($"Open {entry.Source} or another source first.");
            return;
        }

        _ = pages.Open(session, entry.Sql, null);
    }
}
