// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Views;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Shell;

/// <summary>A page about one table or source. Its sections come from features and are created when they are first shown.</summary>
internal sealed class SectionPage : IPage, IRowsOwner
{
    /// <summary>Size of the section names.</summary>
    private const double TextSize = 13;

    /// <summary>Height of the switch.</summary>
    private const double SwitchHeight = 30;

    /// <summary>Space beside the section names.</summary>
    private static readonly Avalonia.Thickness TabPadding = new(12, 4);

    /// <summary>Available sections in display order.</summary>
    private readonly PageSection[] _sections;

    /// <summary>Created sections by position.</summary>
    private readonly ISection?[] _created;

    /// <summary>Section names.</summary>
    private readonly TabStrip _switch = new();

    /// <summary>Holds the created sections. Only the current one is visible.</summary>
    private readonly Panel _content = new();

    /// <summary>What the sections receive.</summary>
    private readonly SectionContext _context;

    /// <summary>Position of the visible section, or -1 before the first is shown.</summary>
    private int _current = -1;

    /// <summary>Cleanup of the sections that were closed so that they open again.</summary>
    private Task _closing = Task.CompletedTask;

    /// <summary>Whether the page was closed.</summary>
    private bool _closed;

    /// <summary>Initializes a new instance of the <see cref="SectionPage"/> class.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <param name="item">Table or view, or null for the source.</param>
    /// <param name="key">Page identity.</param>
    /// <param name="sections">Sections in display order.</param>
    private SectionPage(AppShell shell, IDataSession session, CatalogItem? item, string key, PageSection[] sections)
    {
        _sections = sections;
        _created = new ISection?[sections.Length];
        _context = new(shell, session, item, Go, Update);
        Key = key;
        Title = new(new(item?.Name ?? session.Name, item is null ? string.Empty : session.Name));
        View = CreateLayout();
    }

    /// <inheritdoc/>
    public Control View { get; }

    /// <inheritdoc/>
    public StateSignal<PageTitle> Title { get; }

    /// <inheritdoc/>
    public IDataSession Session => _context.Session;

    /// <inheritdoc/>
    public string Key { get; }

    /// <inheritdoc/>
    public CatalogItem? Item => _context.Item;

    /// <inheritdoc/>
    public IReadOnlyList<Control> Areas => _sections.Length > 1 ? [_switch, .. Current?.Areas ?? []] : Current?.Areas ?? [];

    /// <inheritdoc/>
    public RowsOffer? Offer => (Current as IRowsOwner)?.Offer;

    /// <summary>Gets the visible section, or null before one is shown.</summary>
    internal ISection? Current => _current < 0 ? null : _created[_current];

    /// <summary>Gets the identifier of the visible section, or null.</summary>
    internal string? CurrentId => _current < 0 ? null : _sections[_current].Id;

    /// <summary>Gets a value indicating whether the user can be working in the visible section, although something that was started before asks for another one now.</summary>
    private bool IsBusy => _current >= 0 && _context.Shell.Steps.IsLate && ReferenceEquals(_context.Shell.Pages.Current, this);

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        _closed = true;
        foreach (var section in _created)
        {
            if (section is not null)
            {
                await section.DisposeAsync();
            }
        }

        // The source can close after this. A failure belongs to the change that closed these sections.
        await _closing.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
        Title.Dispose();
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Focus() => Current?.Focus();

    /// <inheritdoc/>
    public bool HandleKey(Key key, KeyModifiers modifiers)
    {
        var position = key - Avalonia.Input.Key.D1;
        if (modifiers == Gestures.SectionModifier && position >= 0 && position < _sections.Length)
        {
            Select(position, true);
            return true;
        }

        return Current?.HandleKey(key, modifiers) == true;
    }

    /// <inheritdoc/>
    public async ValueTask<bool> CanCloseAsync()
    {
        for (var index = 0; index < _created.Length; index++)
        {
            if (_created[index] is not { IsChanged: true } section)
            {
                continue;
            }

            Reveal(index);
            if (!await section.CanCloseAsync())
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Opens or activates the page of a table or source.</summary>
    /// <param name="kind">Page kind, such as <c>table</c>.</param>
    /// <param name="target">Table and its source, or only the source.</param>
    /// <param name="sections">Every registered section of this kind of page.</param>
    /// <param name="id">Section to show, or null for the first one or the one that is already visible.</param>
    /// <param name="activates">Whether the page becomes visible and takes the keyboard. Otherwise, only its tab appears.</param>
    /// <returns>The page, or null when no section applies.</returns>
    internal static SectionPage? Open(string kind, CommandTarget target, List<PageSection> sections, string? id, bool activates = true)
    {
        var available = sections.FindAll(section => section.Applies(target));
        if (available.Count == 0)
        {
            return null;
        }

        available.Sort(static (left, right) => left.Order.CompareTo(right.Order));
        var (shell, session, item) = (target.Shell, target.Source, target.Item);
        var key = PageKey.Of(kind, session, item);
        var page = shell.Pages.Open(key, () => new SectionPage(shell, session, item, key, [.. available]), session, activates);
        if (id is not null)
        {
            page.Go(id, activates);
        }

        if (page._current < 0)
        {
            page.Select(0, activates && !shell.Steps.IsLate);
        }

        return page;
    }

    /// <summary>Shows a section by its identity, unless the user has continued in another one meanwhile.</summary>
    /// <param name="id">Section identity.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Go(string id) => Go(id, true);

    /// <summary>Shows the first section.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void GoFirst() => Go(_sections[0].Id);

    /// <summary>Asks about unsaved changes of every section but one.</summary>
    /// <param name="keep">Section that is not asked, or null.</param>
    /// <returns>Whether the other sections can be closed.</returns>
    internal async Task<bool> CanReopenAsync(ISection? keep)
    {
        for (var index = 0; index < _created.Length; index++)
        {
            if (_created[index] is not { IsChanged: true } section || ReferenceEquals(section, keep))
            {
                continue;
            }

            Reveal(index);
            if (!await section.CanCloseAsync())
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Closes every section but one, so that they show the current structure when they open again.</summary>
    /// <param name="keep">Section that stays, or null.</param>
    /// <returns>Completion of the cleanup.</returns>
    internal async Task ReopenAsync(ISection? keep)
    {
        var current = _current;
        var closing = new List<ISection>();
        for (var index = 0; index < _created.Length; index++)
        {
            if (_created[index] is not { } section || ReferenceEquals(section, keep))
            {
                continue;
            }

            // Every section leaves the page at once, so that nobody works in one that is about to close.
            _created[index] = null;
            _ = _content.Children.Remove(section.View);
            _current = index == _current ? -1 : _current;
            closing.Add(section);
        }

        // The first part of each cleanup remembers how a section was arranged, before the next one opens.
        var closed = Task.WhenAll(closing.ConvertAll(static section => section.DisposeAsync().AsTask()));
        _closing = Task.WhenAll(_closing, closed);
        await closed;

        if (_current < 0)
        {
            Select(current, false);
        }

        Update();
    }

    /// <summary>Shows a section, unless an operation is running.</summary>
    /// <param name="id">Section identity.</param>
    /// <param name="focus">Whether the keyboard moves to the section.</param>
    private void Go(string id, bool focus)
    {
        var index = Array.FindIndex(_sections, section => section.Id == id);
        if (index >= 0 && !IsBusy)
        {
            Select(index, focus && !_context.Shell.Steps.IsLate);
        }
    }

    /// <summary>Creates the switch and the area of the sections.</summary>
    /// <returns>The content of the page.</returns>
    private DockPanel CreateLayout()
    {
        AutomationProperties.SetName(_switch, "Sections");
        foreach (var section in _sections)
        {
            _ = _switch.Items.Add(new TabStripItem { Content = section.Title, FontSize = TextSize, MinHeight = SwitchHeight, Padding = TabPadding });
        }

        _switch.SelectionChanged += (_, _) => Select(_switch.SelectedIndex, false);
        var scroll = new ScrollViewer
        {
            Content = _switch,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            IsVisible = _sections.Length > 1,
        };
        var layout = new DockPanel();
        layout.Children.Add(Build.Docked(scroll, Dock.Top));
        layout.Children.Add(_content);
        return layout;
    }

    /// <summary>Shows a section with unsaved work before it asks about it, unless the user works in another one.</summary>
    /// <param name="index">Position.</param>
    private void Reveal(int index)
    {
        if (!IsBusy)
        {
            Select(index, false);
        }
    }

    /// <summary>Shows a section and creates it the first time.</summary>
    /// <param name="index">Position.</param>
    /// <param name="focus">Whether the keyboard moves to the section.</param>
    private void Select(int index, bool focus)
    {
        if (_closed || index < 0)
        {
            return;
        }

        if (index != _current)
        {
            if (Current is { } previous)
            {
                previous.View.IsVisible = false;
                previous.Show(false);
            }

            _current = index;
            _switch.SelectedIndex = index;
            if (_created[index] is not { } section)
            {
                section = _sections[index].Create(_context);
                _created[index] = section;
                _content.Children.Add(section.View);
            }

            section.View.IsVisible = true;
            section.Show(true);
        }

        if (focus)
        {
            Focus();
        }
    }

    /// <summary>Marks the page while any section holds work that is not saved.</summary>
    private void Update()
    {
        var changed = Array.Exists(_created, static section => section is { IsChanged: true });
        if (!_closed && changed != Title.Value.IsChanged)
        {
            Title.Value = Title.Value with { IsChanged = changed };
        }
    }
}
