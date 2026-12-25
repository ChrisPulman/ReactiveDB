// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Design;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Design;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Features.Design;

/// <summary>Page of a sequence, function, index or trigger.</summary>
internal sealed class ObjectPage : IPage
{
    /// <summary>Kind of these pages.</summary>
    private const string Kind = "object";

    /// <summary>The application.</summary>
    private readonly AppShell _shell;

    /// <summary>The source.</summary>
    private readonly IDataSession _session;

    /// <summary>The entry.</summary>
    private readonly CatalogItem _item;

    /// <summary>Reads the entry.</summary>
    private readonly LoadPanel<ObjectDetails> _panel;

    /// <summary>Shows the entry.</summary>
    private readonly ObjectView _view;

    /// <summary>Function that is shown, or null.</summary>
    private RoutineDetails? _routine;

    /// <summary>Whether the page was closed.</summary>
    private bool _isClosed;

    /// <summary>Initializes a new instance of the <see cref="ObjectPage"/> class.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <param name="item">Entry.</param>
    /// <param name="key">Key of the page.</param>
    private ObjectPage(AppShell shell, IDataSession session, CatalogItem item, string key)
    {
        _shell = shell;
        _session = session;
        _item = item;
        Key = key;
        Title = new(new(item.Name, session.Name));
        var definition = DefinitionView.Create(shell.Work.Report, shell.OpenEditor is { } open ? sql => open(session, sql, item.Name) : null);
        _view = ObjectView.Create(definition, shell.Work.Report);
        _panel = new($"Reading {item.Name}…", (_, token) => ObjectDetails.ReadAsync(session, item, token), Show, shell.Work.Report);
    }

    /// <inheritdoc/>
    public Control View => _panel.View;

    /// <inheritdoc/>
    public StateSignal<PageTitle> Title { get; }

    /// <inheritdoc/>
    public IDataSession Session => _session;

    /// <inheritdoc/>
    public string Key { get; }

    /// <inheritdoc/>
    public CatalogItem Item => _item;

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        _isClosed = true;
        await _panel.DisposeAsync();
        _view.Dispose();
        Title.Dispose();
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Focus() => _panel.Focus(() => _ = FocusFinder.Focus(_view));

    /// <inheritdoc/>
    public bool HandleKey(Key key, KeyModifiers modifiers)
    {
        if (key is not Avalonia.Input.Key.F5 || modifiers != KeyModifiers.None)
        {
            return false;
        }

        _ = LoadAsync();
        return true;
    }

    /// <summary>Opens the page of an entry, or shows it when it is already open.</summary>
    /// <param name="target">Selected entry.</param>
    internal static void Open(CommandTarget target)
    {
        var (shell, session, item) = (target.Shell, target.Source, target.Item!);
        var key = $"{PageKey.Of(Kind, session, item)}|{item.Arguments}";
        var page = shell.Pages.Open(key, () => new ObjectPage(shell, session, item, key), session);
        _ = page.LoadAsync();
    }

    /// <summary>Opens the page of a sequence or function that was just created.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <param name="item">Entry with its name and place, or null when the dialog was closed.</param>
    /// <returns>Completion of the search.</returns>
    internal static async Task OpenNewAsync(AppShell shell, IDataSession session, CatalogItem? item)
    {
        if (item is null)
        {
            return;
        }

        var (_, found) = await shell.Work.RunAsync($"Reading {item.Name}", token => DesignCatalog.ProgramAsync(session, item, token));
        if (found is not null)
        {
            Open(new(shell, session, found));
        }
    }

    /// <summary>Reads the entry again.</summary>
    /// <returns>Completion of the read.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task LoadAsync() => _panel.LoadAsync();

    /// <summary>Shows the entry with the buttons that make sense for it.</summary>
    /// <param name="details">Facts and definition.</param>
    /// <returns>The view.</returns>
    private ObjectView Show(ObjectDetails details)
    {
        _routine = details.Routine;
        var actions = new List<Button>();
        if (_routine is { } routine && RoutineCall.CanRun(routine))
        {
            var run = Build.Action("Run…", "Enter the parameters and see the result", () => _ = RunAsync());
            Build.Emphasize(run);
            actions.Add(run);
        }

        if (_item.Owner is { } owner)
        {
            actions.Add(Build.Action("Open table", $"Show the structure of {owner}", () =>
                _ = _shell.OpenTable(_session, new(CatalogKind.Table, owner, _item.Schema, null, _item.Database), SectionIds.Structure)));
        }

        var target = new CommandTarget(_shell, _session, _item, this);
        foreach (var (id, text) in ((string Id, string Text)[])[(ObjectCommands.Change, "Change…"), (CommandIds.Rename, "Rename…"), (CommandIds.Drop, "Delete…")])
        {
            if (_shell.Commands.Find(id) is { } command && command.IsReady(target))
            {
                actions.Add(Build.Action(text, command.Tip, () => _ = _shell.Commands.RunAsync(command, target)));
            }
        }

        _view.Show(details, actions);
        return _view;
    }

    /// <summary>Asks for the parameters, runs the function and shows its rows.</summary>
    /// <returns>Completion of the dialog.</returns>
    private async Task RunAsync()
    {
        var routine = _routine!;
        if (await RunForm.ShowAsync(_shell, _session, routine) is { } results && !_isClosed)
        {
            _view.ShowResults(results);
        }
    }
}
