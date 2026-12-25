// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Input;

namespace ReactiveDB.UI.Shell;

/// <summary>Compares and describes shortcuts. Control stands for Command on macOS.</summary>
internal static class Gestures
{
    /// <summary>Modifiers that start a command.</summary>
    private const KeyModifiers Primary = KeyModifiers.Control | KeyModifiers.Meta;

    /// <summary>Reports whether Control or Command is held.</summary>
    /// <param name="modifiers">Held modifiers.</param>
    /// <returns>Whether a command modifier is held.</returns>
    internal static bool IsCommand(KeyModifiers modifiers) => (modifiers & Primary) != 0;

    /// <summary>Compares pressed keys with a shortcut.</summary>
    /// <param name="gesture">Shortcut.</param>
    /// <param name="key">Pressed key.</param>
    /// <param name="modifiers">Held modifiers.</param>
    /// <returns>Whether they match.</returns>
    internal static bool Matches(KeyGesture gesture, Key key, KeyModifiers modifiers)
    {
        const KeyModifiers secondary = KeyModifiers.Alt | KeyModifiers.Shift;
        return gesture.Key == key
            && IsCommand(gesture.KeyModifiers) == IsCommand(modifiers)
            && (gesture.KeyModifiers & secondary) == (modifiers & secondary);
    }

    /// <summary>Describes a shortcut.</summary>
    /// <param name="gesture">Shortcut.</param>
    /// <returns>Display text.</returns>
    internal static string Text(KeyGesture gesture)
    {
        var parts = new List<string>();
        if (IsCommand(gesture.KeyModifiers))
        {
            parts.Add(OperatingSystem.IsMacOS() ? "Cmd" : "Ctrl");
        }

        if ((gesture.KeyModifiers & KeyModifiers.Alt) != 0)
        {
            parts.Add("Alt");
        }

        if ((gesture.KeyModifiers & KeyModifiers.Shift) != 0)
        {
            parts.Add("Shift");
        }

        parts.Add(KeyName(gesture.Key));
        return string.Join('+', parts);
    }

    /// <summary>Names a key as it is printed on a keyboard.</summary>
    /// <param name="key">Key.</param>
    /// <returns>Display text.</returns>
    private static string KeyName(Key key) => key switch
    {
        Key.PageUp => "Page Up",
        Key.PageDown => "Page Down",
        Key.Escape => "Esc",
        Key.Enter => "Enter",
        Key.OemComma => ",",
        Key.OemQuestion => "/",
        Key.OemPlus => "+",
        Key.OemMinus => "-",
        Key.OemCloseBrackets => "]",
        >= Key.D0 and <= Key.D9 => (key - Key.D0).ToString(System.Globalization.CultureInfo.InvariantCulture),
        _ => key.ToString(),
    };
}
