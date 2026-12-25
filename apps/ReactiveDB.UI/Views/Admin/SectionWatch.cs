// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Threading;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Concurrency;
using ReactiveUI.Primitives.Disposables;

namespace ReactiveDB.UI.Views.Admin;

/// <summary>Tells a section when it can be out of date, because work on its source has finished or the user returns to its page.</summary>
internal sealed class SectionWatch : IDisposable
{
    /// <summary>Page and source.</summary>
    private readonly SectionContext _context;

    /// <summary>Content of the section.</summary>
    private readonly Control _view;

    /// <summary>Updates the section, which the user sees at that time.</summary>
    private readonly Action _update;

    /// <summary>Subscriptions to work and pages.</summary>
    private readonly MultipleDisposable _subscriptions = [];

    /// <summary>Whether the section is the selected one of its page.</summary>
    private bool _isSelected;

    /// <summary>Whether work on the source was running.</summary>
    private bool _wasBusy;

    /// <summary>Initializes a new instance of the <see cref="SectionWatch"/> class.</summary>
    /// <param name="context">Page and source.</param>
    /// <param name="view">Content of the section.</param>
    /// <param name="update">Updates the section.</param>
    private SectionWatch(SectionContext context, Control view, Action update)
    {
        _context = context;
        _view = view;
        _update = update;
    }

    /// <summary>Gets a value indicating whether the user sees the section. Another page can cover it.</summary>
    internal bool IsSeen => _isSelected && _view.IsEffectivelyVisible;

    /// <summary>Gets a value indicating whether the source has changed since the section was read.</summary>
    internal bool IsStale { get; private set; }

    /// <inheritdoc/>
    public void Dispose()
    {
        _isSelected = false;
        _subscriptions.Dispose();
    }

    /// <summary>Starts to watch.</summary>
    /// <param name="context">Page and source.</param>
    /// <param name="view">Content of the section.</param>
    /// <param name="update">Updates the section. It is called only while the user sees the section.</param>
    /// <returns>The watch, which the section disposes.</returns>
    internal static SectionWatch Create(SectionContext context, Control view, Action update)
    {
        var watch = new SectionWatch(context, view, update);
        _ = context.Shell.Work.Items.ObserveOn(AvaloniaScheduler.For(Dispatcher.UIThread)).Subscribe(watch.OnWork).DisposeWith(watch._subscriptions);
        _ = context.Shell.Pages.Activated.Subscribe(_ => watch.Update()).DisposeWith(watch._subscriptions);
        return watch;
    }

    /// <summary>Remembers whether the section is the selected one of its page.</summary>
    /// <param name="isSelected">Whether it is.</param>
    internal void Select(bool isSelected) => _isSelected = isSelected;

    /// <summary>Remembers that the section is being read.</summary>
    internal void Restart() => IsStale = false;

    /// <summary>Remembers that the source has changed, and updates the section when the user sees it.</summary>
    internal void Invalidate()
    {
        IsStale = true;
        Update();
    }

    /// <summary>Updates the section when the user sees it.</summary>
    private void Update()
    {
        if (IsSeen)
        {
            _update();
        }
    }

    /// <summary>Finds the end of work on the source.</summary>
    /// <param name="items">Work that was running when the list of work changed. Short work can be over by now.</param>
    private void OnWork(IReadOnlyList<WorkItem> items)
    {
        var isBusy = false;
        foreach (var item in items)
        {
            isBusy |= ReferenceEquals(item.Exclusive, _context.Session);
        }

        if (_wasBusy && !isBusy)
        {
            Invalidate();
        }

        _wasBusy = isBusy;
    }
}
