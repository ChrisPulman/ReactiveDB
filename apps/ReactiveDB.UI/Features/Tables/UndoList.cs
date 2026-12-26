// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Features.Tables;

/// <summary>The saved changes with a button for each. Every change keeps its line while others are recorded or become too old, so that a click or a key never reaches another one.</summary>
internal sealed class UndoList
{
    /// <summary>Space between two changes.</summary>
    internal const double Gap = 10;

    /// <summary>Called with the change to take back.</summary>
    private readonly Action<UndoEntry> _choose;

    /// <summary>Moves the keyboard when the button that had it is gone.</summary>
    private readonly Action _leave;

    /// <summary>One line for each change.</summary>
    private readonly StackPanel _lines = new() { Spacing = Gap };

    /// <summary>Text instead of the lines while there are none.</summary>
    private readonly TextBlock _empty = Build.Text("Nothing was changed yet.");

    /// <summary>Changes of the lines, in the same order.</summary>
    private readonly List<UndoEntry> _shown = [];

    /// <summary>Moves no line while a button is held down.</summary>
    private readonly PressGuard _guard;

    /// <summary>Changes that wait until the pointer leaves the lines, or null.</summary>
    private IReadOnlyList<UndoEntry>? _waiting;

    /// <summary>Initializes a new instance of the <see cref="UndoList"/> class.</summary>
    /// <param name="choose">Called with the change to take back.</param>
    /// <param name="leave">Moves the keyboard when the button that had it is gone.</param>
    private UndoList(Action<UndoEntry> choose, Action leave)
    {
        (_choose, _leave) = (choose, leave);
        _guard = PressGuard.Create(_lines);
    }

    /// <summary>Gets the lines, or the text that replaces them.</summary>
    internal StackPanel View { get; } = new();

    /// <summary>Creates an empty list.</summary>
    /// <param name="choose">Called with the change to take back.</param>
    /// <param name="leave">Moves the keyboard when the button that had it is gone. The button of another change must not receive it, because the next key could press it.</param>
    /// <returns>The list.</returns>
    internal static UndoList Create(Action<UndoEntry> choose, Action leave)
    {
        var list = new UndoList(choose, leave);
        AutomationProperties.SetName(list._lines, "Saved changes, newest first");
        list._lines.PropertyChanged += (_, e) =>
        {
            if (e.Property == InputElement.IsPointerOverProperty && list._waiting is { } entries)
            {
                list.Show(entries);
            }
        };
        list.View.Children.AddRange([list._lines, list._empty]);
        return list;
    }

    /// <summary>Shows the present changes, as soon as no button is held down and the pointer is not over the lines. A click would undo another change than the one that the user sees.</summary>
    /// <param name="entries">Changes, newest first.</param>
    internal void Show(IReadOnlyList<UndoEntry> entries)
    {
        if (_lines.IsPointerOver)
        {
            _waiting = entries;
            return;
        }

        _waiting = null;
        _guard.Run(() => Update(entries));
    }

    /// <summary>Reports whether a change is among others. Two changes can have the same description.</summary>
    /// <param name="entries">Changes.</param>
    /// <param name="entry">Change.</param>
    /// <returns>Whether it is.</returns>
    private static bool Contains(IReadOnlyList<UndoEntry> entries, UndoEntry entry)
    {
        foreach (var other in entries)
        {
            if (ReferenceEquals(other, entry))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Removes the lines of changes that are gone, and adds a line for each new one.</summary>
    /// <param name="entries">Changes, newest first. Those that stay keep their order.</param>
    private void Update(IReadOnlyList<UndoEntry> entries)
    {
        var isLeft = false;
        for (var index = _shown.Count - 1; index >= 0; index--)
        {
            if (Contains(entries, _shown[index]))
            {
                continue;
            }

            isLeft |= FocusFinder.IsWithin(_lines.Children[index]);
            _shown.RemoveAt(index);
            _lines.Children.RemoveAt(index);
        }

        for (var index = 0; index < entries.Count; index++)
        {
            if (index < _shown.Count && ReferenceEquals(_shown[index], entries[index]))
            {
                continue;
            }

            _shown.Insert(index, entries[index]);
            _lines.Children.Insert(index, CreateLine(entries[index]));
        }

        _empty.IsVisible = _shown.Count == 0;
        if (isLeft)
        {
            _leave();
        }
    }

    /// <summary>Creates the line of a change.</summary>
    /// <param name="entry">Change.</param>
    /// <returns>The line.</returns>
    private DockPanel CreateLine(UndoEntry entry)
    {
        var action = Build.Action(entry.IsUndo ? "Repeat" : "Undo", entry.Refusal ?? entry.Title, () => _choose(entry));
        action.IsEnabled = entry.Refusal is null;
        action.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetName(action, entry.Title);
        var time = entry.Time.ToLocalTime().ToString("T", CultureInfo.CurrentCulture);
        var texts = new StackPanel();
        texts.Children.AddRange([Build.Text(entry.IsUndo ? $"Undone: {entry.Description}" : entry.Description), Build.Text(entry.Refusal is null ? time : $"{time}. {entry.Refusal}", Palette.Muted)]);
        var line = new DockPanel { HorizontalSpacing = Gap };
        line.Children.Add(Build.Docked(action, Dock.Right));
        line.Children.Add(texts);
        return line;
    }
}
