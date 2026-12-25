// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Input;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features.Tables;

/// <summary>Shortcuts that work while the rows of a table are used. They do not belong to the commands, because other pages use the same keys for something else.</summary>
internal static class TableKeys
{
    /// <summary>Commands with their shortcuts, and whether a text input leaves the keys to the command.</summary>
    private static readonly (string Id, KeyGesture Gesture, bool InText)[] Keys =
    [
        (TableCommandIds.Refresh, new(Key.F5), true),
        (TableCommandIds.Save, new(Key.S, KeyModifiers.Control), true),
        (TableCommandIds.Form, new(Key.Enter, KeyModifiers.Alt), true),
        (TableCommandIds.Find, new(Key.F, KeyModifiers.Control | KeyModifiers.Shift), true),
        (TableCommandIds.Filter, new(Key.L, KeyModifiers.Control), true),
        (TableCommandIds.Undo, new(Key.Z, KeyModifiers.Control), false),
        (TableCommandIds.Redo, new(Key.Y, KeyModifiers.Control), false),
        (TableCommandIds.Redo, new(Key.Z, KeyModifiers.Control | KeyModifiers.Shift), false),
        (TableCommandIds.Add, new(Key.Insert), false),
        (TableCommandIds.Add, new(Key.N, KeyModifiers.Control | KeyModifiers.Shift), true),
        (TableCommandIds.Duplicate, new(Key.D, KeyModifiers.Control | KeyModifiers.Shift), true),
        (TableCommandIds.Delete, new(Key.Delete, KeyModifiers.Control), false),
        (TableCommandIds.SetNull, new(Key.D0, KeyModifiers.Control), false),
        (TableCommandIds.FillDown, new(Key.D, KeyModifiers.Control), false),
        (TableCommandIds.Paste, new(Key.V, KeyModifiers.Control), false),
        (TableCommandIds.OpenValue, new(Key.F2, KeyModifiers.Shift), false),
    ];

    /// <summary>Finds the command of pressed keys.</summary>
    /// <param name="key">Pressed key.</param>
    /// <param name="modifiers">Held modifiers.</param>
    /// <param name="isTyping">Whether a text input has the keyboard.</param>
    /// <returns>The identifier, or null.</returns>
    internal static string? Find(Key key, KeyModifiers modifiers, bool isTyping)
    {
        foreach (var (id, gesture, inText) in Keys)
        {
            if ((inText || !isTyping) && Gestures.Matches(gesture, key, modifiers))
            {
                return id;
            }
        }

        return null;
    }

    /// <summary>Checks whether a command changes rows or stores the changes.</summary>
    /// <param name="id">Command identifier.</param>
    /// <returns>Whether it has to wait while the changes are being stored.</returns>
    internal static bool Changes(string id) => id
        is TableCommandIds.Add
        or TableCommandIds.Duplicate
        or TableCommandIds.Delete
        or TableCommandIds.SetNull
        or TableCommandIds.FillDown
        or TableCommandIds.Paste
        or TableCommandIds.Undo
        or TableCommandIds.Redo
        or TableCommandIds.Save;

    /// <summary>Checks whether a command uses the current row.</summary>
    /// <param name="id">Command identifier.</param>
    /// <returns>Whether it does nothing while no row is selected.</returns>
    internal static bool NeedsRow(string id) => id
        is TableCommandIds.Duplicate
        or TableCommandIds.Delete
        or TableCommandIds.SetNull
        or TableCommandIds.FillDown
        or TableCommandIds.Paste
        or TableCommandIds.OpenValue;

    /// <summary>Gets the shortcut to show beside a command.</summary>
    /// <param name="id">Command identifier.</param>
    /// <returns>The shortcut, or null.</returns>
    internal static KeyGesture? For(string id)
    {
        foreach (var (candidate, gesture, _) in Keys)
        {
            if (candidate == id)
            {
                return gesture;
            }
        }

        return null;
    }

    /// <summary>Lists the shortcuts for the help.</summary>
    /// <param name="commands">Registered commands, which name them.</param>
    /// <returns>The shortcuts.</returns>
    internal static Shortcut[] List(CommandList commands) =>
    [
        .. Array.ConvertAll(Keys, key => new Shortcut(CommandGroup.Rows, Gestures.Text(key.Gesture), commands.Find(key.Id)?.Title ?? key.Id)),
        new(CommandGroup.Rows, "Enter or F2", "Edit the current value of a table"),
        new(CommandGroup.Rows, "Delete", "Delete the selected rows, or remove the selected values"),
        new(CommandGroup.Rows, "F4", "Open the list or calendar of a value"),
        new(CommandGroup.Rows, "Space", "Change a yes or no value"),
        new(CommandGroup.Rows, "Ctrl+Up and Ctrl+Down", "Show another row in the form"),
    ];
}
