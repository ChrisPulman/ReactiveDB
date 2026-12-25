// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.ExceptionServices;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Shell;

/// <summary>Open pages below their tabs, or the start page.</summary>
internal sealed class Workspace : UserControl, IDisposable
{
    /// <summary>Open pages in tab order.</summary>
    private readonly List<IPage> _items = [];

    /// <summary>Control that had the keyboard when a page was left.</summary>
    private readonly Dictionary<IPage, InputElement> _focused = [];

    /// <summary>Pages that are asking whether they can close.</summary>
    private readonly HashSet<IPage> _asking = [];

    /// <summary>Holds the content of every page. Only the active one is visible.</summary>
    private readonly Panel _content = new();

    /// <summary>Shared parts of the application.</summary>
    private readonly AppShell _shell;

    /// <summary>Page tabs.</summary>
    private readonly PageStrip _strip;

    /// <summary>Shown while no page is open.</summary>
    private readonly StartPage _start;

    /// <summary>Course of events that has closed the active page, and the moment when it did. The page that is visible since then was not chosen by the user.</summary>
    private (object? Course, long Moment) _left;

    /// <summary>Initializes a new instance of the <see cref="Workspace"/> class.</summary>
    /// <param name="shell">Application.</param>
    private Workspace(AppShell shell)
    {
        _shell = shell;
        _strip = PageStrip.Create(this, page => shell.Commands.Menu(CommandPlaces.PageMenu, new(shell, page.Session, page.Item, page)));
        _start = StartPage.Create(shell);
        Notice = Views.Tables.NoticeBar.Create(FocusCurrent);
    }

    /// <summary>Gets the open pages in tab order.</summary>
    internal IReadOnlyList<IPage> Items => _items;

    /// <summary>Gets the active page, or null when the start page is visible.</summary>
    internal IPage? Current { get; private set; }

    /// <summary>Gets a value indicating whether another page can become active. Pages that opened in the background can have tabs while the start page is still visible.</summary>
    internal bool CanStep => _items.Count > (Current is null ? 0 : 1);

    /// <summary>Gets a signal raised after another page became active. Its value is null when no page is left.</summary>
    internal Signal<IPage?> Activated { get; } = new();

    /// <summary>Gets a value indicating whether the present page became active by itself while the keyboard was somewhere else, such as after another page had closed.</summary>
    internal bool IsQuiet { get; private set; }

    /// <summary>Gets the notice above the active page.</summary>
    internal Views.Tables.NoticeBar Notice { get; }

    /// <summary>Gets the page shown while no other page is open.</summary>
    internal StartPage Start => _start;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => Activated.Dispose();

    /// <summary>Creates an empty workspace.</summary>
    /// <param name="shell">Application.</param>
    /// <returns>The control.</returns>
    internal static Workspace Create(AppShell shell)
    {
        var view = new Workspace(shell);
        view._strip.IsVisible = false;
        view._content.Children.Add(view._start);

        // A row that takes its height from the tabs measures them the same way in every window. With another height a tab would keep its old width when its title changes at the same time.
        var layout = new Grid { RowDefinitions = new("Auto,Auto,*") };
        layout.Children.Add(view._strip);
        layout.Children.Add(Build.Placed(view.Notice, 1, 0));
        layout.Children.Add(Build.Placed(view._content, 1 + 1, 0));
        view.Content = layout;
        return view;
    }

    /// <summary>Finds an open page.</summary>
    /// <param name="key">Identity of the content.</param>
    /// <param name="session">Source of the page, or null for any. Two connections to one server have the same keys, but different users or modes.</param>
    /// <returns>The page, or null when it is not open.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal IPage? Find(string key, IDataSession? session) => _items.Find(item => item.Key == key && (session is null || ReferenceEquals(item.Session, session)));

    /// <summary>Activates the page with a key, or creates it. When the user has continued with something else, only the tab of a new page appears, and the status bar tells that it is open.</summary>
    /// <typeparam name="T">Page type.</typeparam>
    /// <param name="key">Identity of the content, such as <c>data:location:schema.table</c>.</param>
    /// <param name="create">Creates the page when it is not open. The workspace owns and disposes it.</param>
    /// <param name="session">Source of the page, or null for any.</param>
    /// <param name="activates">Whether the page becomes visible and takes the keyboard. Otherwise, only its tab appears beside the other ones.</param>
    /// <returns>The page. Continue with it and never with <see cref="Current"/>, which can be another one.</returns>
    internal T Open<T>(string key, Func<T> create, IDataSession? session = null, bool activates = true)
        where T : class, IPage
    {
        if (Find(key, session) is not T page)
        {
            page = create();
            _items.Add(page);
            page.View.IsVisible = false;
            _content.Children.Add(page.View);
            _strip.Add(page);
            _strip.IsVisible = true;
        }

        if (activates)
        {
            Activate(page);
        }
        else
        {
            ShowAlone(page);
        }

        return page;
    }

    /// <summary>Makes a page visible. When the user has continued with something else, the visible page and the keyboard stay, and the status bar tells that the page is open.</summary>
    /// <param name="page">Open page.</param>
    /// <param name="focus">Whether the keyboard moves to the page.</param>
    internal void Activate(IPage page, bool focus = true)
    {
        if (!_items.Contains(page))
        {
            return;
        }

        if (!_shell.Steps.IsLate)
        {
            Show(page, focus);
            return;
        }

        if (ReferenceEquals(page, Current))
        {
            return;
        }

        if (ReplacesClosed())
        {
            Show(page, focus && HasKeyboard());
            return;
        }

        ShowAlone(page);
        _shell.Work.Report($"{page.Title.Value.Text} is open.");
    }

    /// <summary>Activates the next or previous page.</summary>
    /// <param name="offset">Direction.</param>
    internal void Step(int offset)
    {
        if (!CanStep)
        {
            return;
        }

        var current = Current is { } page ? _items.IndexOf(page) : Math.Min(0, -offset);
        Activate(_items[(current + offset + _items.Count) % _items.Count]);
    }

    /// <summary>Moves a tab.</summary>
    /// <param name="page">Open page.</param>
    /// <param name="position">New position, which is limited to the existing tabs.</param>
    internal void Move(IPage page, int position)
    {
        var from = _items.IndexOf(page);
        var to = Math.Clamp(position, 0, Math.Max(0, _items.Count - 1));
        if (from < 0 || from == to)
        {
            return;
        }

        var focused = FocusFinder.Current(this);
        _items.RemoveAt(from);
        _items.Insert(to, page);
        _strip.Move(from, to);
        _ = focused?.Focus();
    }

    /// <summary>Moves the keyboard to the active page, or to the start page.</summary>
    internal void FocusCurrent()
    {
        if (Current is { } page)
        {
            Enter(page);
        }
        else
        {
            _ = FocusFinder.Focus(_start);
        }
    }

    /// <summary>Closes a page after asking about unsaved work.</summary>
    /// <param name="page">Page.</param>
    /// <returns>Whether it closed.</returns>
    internal async Task<bool> CloseAsync(IPage page)
    {
        if (!await CanCloseAsync(page))
        {
            return false;
        }

        await RemoveAsync(page);
        return true;
    }

    /// <summary>Closes several pages after asking about unsaved work. It stops when the user keeps one.</summary>
    /// <param name="pages">Pages.</param>
    /// <returns>Whether all of them closed.</returns>
    internal async Task<bool> CloseAsync(IReadOnlyList<IPage> pages)
    {
        // The caller can pass the live list of pages.
        foreach (var page in (IPage[])[.. pages])
        {
            if (!await CloseAsync(page))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Asks the pages of a source about unsaved work without closing them.</summary>
    /// <param name="session">Source, or null for every page.</param>
    /// <returns>Whether all of them can close.</returns>
    internal async Task<bool> CanCloseAsync(IDataSession? session)
    {
        foreach (var page in Of(session))
        {
            if (!await CanCloseAsync(page))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Closes the pages of a source without asking. A page that fails does not keep the others open.</summary>
    /// <param name="session">Source, or null for every page.</param>
    /// <returns>Completion of their work.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task RemoveAsync(IDataSession? session) => RemoveAllAsync(Of(session));

    /// <summary>Closes pages without asking. All of them leave at once, so that nobody works in one that is about to close. A page that fails does not keep the others open.</summary>
    /// <param name="pages">Pages.</param>
    /// <returns>Completion of their work.</returns>
    internal async Task RemoveAllAsync(List<IPage> pages)
    {
        // The active page leaves last. The one that takes its place then stays open.
        List<IPage> leaving = [.. pages.FindAll(page => !ReferenceEquals(page, Current)), .. pages.FindAll(page => ReferenceEquals(page, Current))];
        var problems = await Task.WhenAll(leaving.ConvertAll(page => WorkTracker.TryAsync(() => RemoveAsync(page))));
        if (Array.FindLast(problems, static problem => problem is not null) is { } last)
        {
            ExceptionDispatchInfo.Throw(last);
        }
    }

    /// <summary>Lists the pages of a source.</summary>
    /// <param name="session">Source, or null for every page.</param>
    /// <returns>A list that does not change when pages close.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private List<IPage> Of(IDataSession? session) => _items.FindAll(page => session is null || ReferenceEquals(page.Session, session));

    /// <summary>Tells whether the keyboard is in the pages or nowhere, so that it can move to another page.</summary>
    /// <returns>Whether nothing else has it.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private bool HasKeyboard() => FocusFinder.IsWithin(this) || FocusFinder.Current(this) is null;

    /// <summary>Tells whether the present work has closed the active page itself, for example because its table has a new name. The page that follows takes its place.</summary>
    /// <returns>Whether the user has done nothing in the page that is visible instead.</returns>
    private bool ReplacesClosed() => _left.Course is { } course && ReferenceEquals(course, _shell.Steps.Course) && !_shell.Steps.IsAfter(_left.Moment);

    /// <summary>Shows a page that opened in the background when nothing else is open and nobody uses the start page or the explorer.</summary>
    /// <param name="page">Open page.</param>
    private void ShowAlone(IPage page)
    {
        if (Current is null && FocusFinder.Current(this) is null)
        {
            Show(page, false);
        }
    }

    /// <summary>Makes a page visible.</summary>
    /// <param name="page">Open page.</param>
    /// <param name="focus">Whether the keyboard moves to the page.</param>
    private void Show(IPage page, bool focus)
    {
        var changed = !ReferenceEquals(page, Current);
        if (changed)
        {
            Leave();
            Current = page;
            _left = default;
            _start.IsVisible = false;
            page.View.IsVisible = true;
            _strip.Select(page);
        }

        if (focus)
        {
            Enter(page);
        }

        if (!changed)
        {
            return;
        }

        IsQuiet = !focus;
        Activated.OnNext(page);
    }

    /// <summary>Asks a page whether it can close.</summary>
    /// <param name="page">Page.</param>
    /// <returns>Whether it can close.</returns>
    private async Task<bool> CanCloseAsync(IPage page)
    {
        if (!_items.Contains(page) || !_asking.Add(page))
        {
            return false;
        }

        try
        {
            if (page.Title.Value.IsChanged && !_shell.Steps.IsLate)
            {
                Show(page, true);
            }

            return await page.CanCloseAsync();
        }
        finally
        {
            _ = _asking.Remove(page);
        }
    }

    /// <summary>Hides a page at once, then waits for its work to end.</summary>
    /// <param name="page">Page.</param>
    /// <returns>Completion of its work.</returns>
    private async Task RemoveAsync(IPage page)
    {
        var index = _items.IndexOf(page);
        if (index < 0)
        {
            return;
        }

        var active = ReferenceEquals(page, Current);
        var focused = HasKeyboard();
        _items.RemoveAt(index);
        _strip.Remove(page);
        _strip.IsVisible = _items.Count != 0;
        if (active)
        {
            Current = null;
            if (_items.Count == 0)
            {
                ShowStart(focused);
            }
            else
            {
                Show(_items[Math.Min(index, _items.Count - 1)], focused);
            }

            _left = (_shell.Steps.Course, _shell.Steps.Now);
        }

        _ = _content.Children.Remove(page.View);
        _ = _focused.Remove(page);
        await page.DisposeAsync();
    }

    /// <summary>Shows the start page after the last page has closed.</summary>
    /// <param name="focus">Whether the keyboard moves to it.</param>
    private void ShowStart(bool focus)
    {
        _start.IsVisible = true;
        Activated.OnNext(null);
        if (!focus)
        {
            return;
        }

        UpdateLayout();
        _ = FocusFinder.Focus(_start);
    }

    /// <summary>Hides the active page and remembers where the keyboard was.</summary>
    private void Leave()
    {
        if (Current is not { } page)
        {
            return;
        }

        if (FocusFinder.IsWithin(page.View) && FocusFinder.Current(this) is { } focused)
        {
            _focused[page] = focused;
        }

        page.View.IsVisible = false;
    }

    /// <summary>Moves the keyboard to where it was in a page, or to its main control.</summary>
    /// <param name="page">Active page.</param>
    private void Enter(IPage page)
    {
        // A page that was just added has no visual tree before layout.
        UpdateLayout();
        if (FocusFinder.IsWithin(page.View) || (_focused.Remove(page, out var focused) && focused.IsEffectivelyVisible && focused.Focus()))
        {
            return;
        }

        page.Focus();
        if (!FocusFinder.IsWithin(page.View))
        {
            Dispatcher.UIThread.Post(EnterLate, DispatcherPriority.Loaded);
        }
    }

    /// <summary>Moves the keyboard to a page whose controls were not ready before, unless a dialog was opened since then.</summary>
    private void EnterLate()
    {
        if (Current is { } page && !FocusFinder.IsWithin(page.View) && FocusFinder.Current(this)?.FindAncestorOfType<DialogLayer>() is null)
        {
            page.Focus();
        }
    }
}
