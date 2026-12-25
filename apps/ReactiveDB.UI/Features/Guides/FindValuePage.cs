// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.ObjectModel;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Media;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Guides;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Features.Guides;

/// <summary>Finds a value in every table of a source, one table after the other, and shows the rows that contain it.</summary>
internal sealed class FindValuePage : IPage, IRowsOwner
{
    /// <summary>Title of the page.</summary>
    internal const string Name = "Find a value anywhere";

    /// <summary>What the page does.</summary>
    internal const string Description = "Searches every column of every table for a text or number, and lists the tables that contain it.";

    /// <summary>Rows that are shown.</summary>
    private const int PreviewRows = 100;

    /// <summary>Space between the parts of the search.</summary>
    private const double PartGap = 10;

    /// <summary>Space around the search.</summary>
    private static readonly Avalonia.Thickness Padding = new(14, 12, 14, 8);

    /// <summary>Workspace that shows the page.</summary>
    private readonly AppShell _shell;

    /// <summary>Searched source.</summary>
    private readonly GuideSource _source;

    /// <summary>Stops the search when the page closes.</summary>
    private readonly CancellationTokenSource _closing = new();

    /// <summary>Searched text.</summary>
    private readonly TextBox _text = new() { PlaceholderText = "Text or number" };

    /// <summary>Tables that contain the value, in the order in which they are found.</summary>
    private readonly ObservableCollection<ValueMatch> _matches = [];

    /// <summary>Shows the tables.</summary>
    private readonly ListBox _list;

    /// <summary>What was found.</summary>
    private readonly TextBlock _summary = Build.Text(Description, Palette.Muted);

    /// <summary>Starts the search.</summary>
    private readonly Button _find;

    /// <summary>Rows of the selected table.</summary>
    private readonly AnswerView _answer;

    /// <summary>Arranges the search and the rows.</summary>
    private readonly AskLayout _layout;

    /// <summary>Text of the latest search.</summary>
    private string _searched = string.Empty;

    /// <summary>Text to search next, or null.</summary>
    private string? _wanted;

    /// <summary>Stops the running search, or null while none runs.</summary>
    private CancellationTokenSource? _stopping;

    /// <summary>Initializes a new instance of the <see cref="FindValuePage"/> class.</summary>
    /// <param name="shell">Workspace.</param>
    /// <param name="source">Searched source.</param>
    /// <param name="key">Identity of the page.</param>
    private FindValuePage(AppShell shell, GuideSource source, string key)
    {
        _shell = shell;
        _source = source;
        Key = key;
        Title = new(new(Name, source.Session.Name));
        _list = new() { Background = Brushes.Transparent, ItemsSource = _matches, ItemTemplate = new FuncDataTemplate<ValueMatch>(static (match, _) => match is null ? new Panel() : Row(match)) };
        _find = Build.Action("Find", "Search every table (Enter)", () => _ = FindAsync());
        _answer = AnswerView.Create(source.Session, shell.ResultPanes, shell.Work, PreviewRows);
        var parts = new DockPanel { VerticalSpacing = PartGap, Margin = Padding };
        var input = new DockPanel { HorizontalSpacing = Build.Gap };
        input.Children.AddRange([Build.Docked(_find, Dock.Right), _text]);
        parts.Children.AddRange([Build.Docked(input, Dock.Top), Build.Docked(_summary, Dock.Top), _list]);
        _layout = AskLayout.Create(("Search", parts), ("Rows", _answer), "find", shell.Settings);
    }

    /// <inheritdoc/>
    public Control View => _layout;

    /// <inheritdoc/>
    public StateSignal<PageTitle> Title { get; }

    /// <inheritdoc/>
    public IDataSession Session => _source.Session;

    /// <inheritdoc/>
    public string Key { get; }

    /// <inheritdoc/>
    public RowsOffer? Offer => _answer.Sql.Length == 0 ? null : new(Title.Value.Text, Session, null, _answer.Sql, _answer.Results.Selected?.Rows);

    /// <summary>Gets the rows of the selected table.</summary>
    internal AnswerView Answer => _answer;

    /// <summary>Gets the tables that contain the value.</summary>
    internal IReadOnlyList<ValueMatch> Matches => _matches;

    /// <summary>Gets the completion of the latest search.</summary>
    internal Task Working { get; private set; } = Task.CompletedTask;

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await _closing.CancelAsync();
        await Working;
        _stopping?.Dispose();
        await _answer.DisposeAsync();
        _closing.Dispose();
        Title.Dispose();
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Focus() => _ = _text.Focus();

    /// <inheritdoc/>
    public bool HandleKey(Key key, KeyModifiers modifiers)
    {
        switch (key, modifiers)
        {
            case (Avalonia.Input.Key.F5, KeyModifiers.None):
            {
                _answer.Run();
                return true;
            }

            case (Avalonia.Input.Key.Escape, KeyModifiers.None):
            {
                return _answer.Cancel() || CancelSearch();
            }

            default:
            {
                return false;
            }
        }
    }

    /// <summary>Creates the page.</summary>
    /// <param name="shell">Workspace.</param>
    /// <param name="source">Searched source.</param>
    /// <param name="key">Identity of the page.</param>
    /// <returns>The page.</returns>
    internal static FindValuePage Create(AppShell shell, GuideSource source, string key)
    {
        var page = new FindValuePage(shell, source, key);
        Build.Emphasize(page._find);
        AutomationProperties.SetName(page._text, "Text or number to find");
        AutomationProperties.SetName(page._list, "Tables that contain the value");
        AutomationProperties.SetLiveSetting(page._summary, AutomationLiveSetting.Polite);
        page._list.Classes.Add(AppStyles.Dense);
        page._text.KeyDown += page.OnKey;
        page._list.SelectionChanged += (_, _) => page.Show();
        page._list.DoubleTapped += (_, _) => page._layout.Reveal(true);
        page._list.KeyDown += page.OnKey;
        page._answer.Actions.Children.Add(Build.Action("Open in editor", "Continue with the SQL in an editor", page.OpenEditor));
        page._answer.Leave = page.Focus;
        page._answer.Wait(Name, "Enter a text or number and press Enter. Then select a table to see its rows.");
        return page;
    }

    /// <summary>Creates the row of a table.</summary>
    /// <param name="match">Table.</param>
    /// <returns>The row.</returns>
    private static DockPanel Row(ValueMatch match)
    {
        var row = new DockPanel { HorizontalSpacing = Build.Gap };
        var name = Build.Label(GuideTables.Name(match.Table.Item));
        name.FontWeight = FontWeight.SemiBold;
        var columns = match.Problem.Length == 0 ? SqlList.Join(match.Columns, static column => $"{column.Name} ({column.Rows:N0})") : match.Problem;
        var texts = new StackPanel();
        var details = Build.Text(columns, Palette.Muted);
        ToolTip.SetTip(details, columns);
        texts.Children.AddRange([name, details]);
        row.Children.AddRange([Build.Docked(Build.Label(match.Problem.Length == 0 ? StatusText.Rows(match.Rows) : string.Empty, Palette.Muted), Dock.Right), texts]);
        return row;
    }

    /// <summary>Starts with Enter, and shows the rows with Enter in the list.</summary>
    /// <param name="sender">Search or list.</param>
    /// <param name="e">Key details.</param>
    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.Key is not Avalonia.Input.Key.Enter)
        {
            return;
        }

        e.Handled = true;
        if (ReferenceEquals(sender, _list))
        {
            _layout.Reveal(true);
            return;
        }

        _ = FindAsync();
    }

    /// <summary>Starts a search. One for another text that still runs makes room.</summary>
    /// <returns>Completion of the search.</returns>
    private Task FindAsync()
    {
        var text = _text.Text?.Trim() ?? string.Empty;
        if (text.Length == 0 || (text == _searched && _stopping is { IsCancellationRequested: false }))
        {
            return Working;
        }

        _wanted = text;
        if (_stopping is not null)
        {
            _ = _stopping.CancelAsync();
            return Working;
        }

        Working = SearchAsync();
        return Working;
    }

    /// <summary>Stops a running search.</summary>
    /// <returns>Whether a search was running.</returns>
    private bool CancelSearch()
    {
        _wanted = null;
        if (_stopping is null)
        {
            return false;
        }

        _summary.Text = $"Stopping the search for {_searched}…";
        _ = _stopping.CancelAsync();
        return true;
    }

    /// <summary>Searches the wanted text, and what the user wants next in the meantime.</summary>
    /// <returns>Completion of the last search. A failure is reported.</returns>
    private async Task SearchAsync()
    {
        while (_wanted is { } text && !_closing.IsCancellationRequested)
        {
            _wanted = null;
            using var stopping = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
            _stopping = stopping;
            try
            {
                await SearchAsync(text, stopping.Token);
            }
            finally
            {
                _stopping = null;
            }
        }
    }

    /// <summary>Searches one table after the other.</summary>
    /// <param name="text">Searched text.</param>
    /// <param name="stopping">Stops the search.</param>
    /// <returns>Completion of the search. A failure is reported.</returns>
    private async Task SearchAsync(string text, CancellationToken stopping)
    {
        _searched = text;
        _matches.Clear();
        _summary.Text = $"Searching {_source.Session.Name} for {text}…";
        _answer.Wait(Name, "The search is running. The tables that contain the value appear in the list.");
        var isRunning = true;
        var found = new Progress<ValueMatch>(match =>
        {
            if (isRunning && !_closing.IsCancellationRequested)
            {
                _matches.Add(match);
            }
        });
        var (succeeded, result) = await _shell.Work.RunAsync(
            new($"Searching {_source.Session.Name}"),
            async (progress, token) =>
            {
                using var stop = CancellationTokenSource.CreateLinkedTokenSource(token, stopping);
                try
                {
                    return await Task.Run(() => SearchTablesAsync(text, progress, found, stop.Token), stop.Token);
                }
                catch (Exception) when (stopping.IsCancellationRequested)
                {
                    // The page itself stopped the search, which is not an error.
                    return (0, []);
                }
            });
        isRunning = false;
        if (_closing.IsCancellationRequested || _wanted is not null)
        {
            return;
        }

        AddMissing(succeeded ? result.Matches : []);
        _summary.Text = succeeded && !stopping.IsCancellationRequested ? Outcome(text, result.Count) : $"The search for {text} was stopped.";

        // A table that was selected during the search keeps its rows.
        if (_list.SelectedIndex >= 0)
        {
            return;
        }

        _answer.Wait(Name, _matches.Count == 0 ? "No rows to show." : "Select a table to see its rows.");
        _list.SelectedIndex = _matches.Count == 0 ? -1 : 0;
    }

    /// <summary>Lists the last tables, which can arrive with the end of the search before they reach the list.</summary>
    /// <param name="matches">Tables with the value or a problem.</param>
    private void AddMissing(List<ValueMatch> matches)
    {
        foreach (var match in matches)
        {
            if (!_matches.Contains(match))
            {
                _matches.Add(match);
            }
        }
    }

    /// <summary>Describes a finished search.</summary>
    /// <param name="text">Searched text.</param>
    /// <param name="count">Number of searched tables.</param>
    /// <returns>Display text.</returns>
    private string Outcome(string text, int count)
    {
        var tables = 0;
        foreach (var match in _matches)
        {
            tables += match.Problem.Length == 0 ? 1 : 0;
        }

        var failed = _matches.Count - tables;
        var searched = StatusText.Count(count - failed, "table");
        var note = failed == 0 ? string.Empty : $" {StatusText.Count(failed, "table")} could not be searched.";
        return tables == 0 ? $"{text} was not found in {searched}.{note}" : $"{text} was found in {tables:N0} of {searched}.{note}";
    }

    /// <summary>Searches one table after the other, so that the source stays usable and little memory is needed.</summary>
    /// <param name="text">Searched text.</param>
    /// <param name="progress">Receives the current table.</param>
    /// <param name="found">Receives the tables with the value.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>The number of searched tables, and those with the value or a problem.</returns>
    private async Task<(int Count, List<ValueMatch> Matches)> SearchTablesAsync(string text, IProgress<WorkProgress> progress, IProgress<ValueMatch> found, CancellationToken cancellationToken)
    {
        var count = 0;
        var matches = new List<ValueMatch>();
        var tables = await GuideTables.ReadAsync(_source.Session, cancellationToken).ConfigureAwait(false);
        foreach (var table in tables)
        {
            // Views only repeat rows of tables.
            if (table.Item.Kind is CatalogKind.View || table.Columns.Count == 0)
            {
                continue;
            }

            progress.Report(new(GuideTables.Name(table.Item), (double)count / tables.Count));
            count++;
            ValueMatch match;
            try
            {
                match = await ValueSearch.FindAsync(_source, table, text, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception error) when (!cancellationToken.IsCancellationRequested)
            {
                // One table that cannot be read must not hide the others.
                match = new(table, 0, [], string.Empty) { Problem = ErrorText.For(error) };
            }

            if (match.Rows == 0 && match.Problem.Length == 0)
            {
                continue;
            }

            matches.Add(match);
            found.Report(match);
        }

        return (count, matches);
    }

    /// <summary>Shows the rows of the selected table.</summary>
    private void Show()
    {
        if (_list.SelectedItem is not ValueMatch match)
        {
            return;
        }

        if (match.Problem.Length == 0)
        {
            _answer.Ask($"Rows of {GuideTables.Name(match.Table.Item)} that contain {_searched}.", match.Sql);
            return;
        }

        _answer.Wait(GuideTables.Name(match.Table.Item), match.Problem);
    }

    /// <summary>Continues with the query in an editor.</summary>
    private void OpenEditor()
    {
        if (_list.SelectedItem is ValueMatch { Problem: "" } match)
        {
            _shell.OpenEditor?.Invoke(Session, match.Sql, $"{match.Table.Item.Name} with {_searched}");
        }
    }
}
