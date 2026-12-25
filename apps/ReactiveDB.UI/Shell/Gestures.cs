// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Input;

namespace ReactiveDB.UI.Shell;

/// <summary>Compares and describes shortcuts. Control stands for Command on macOS.</summary>
internal static class Gestures
{
    /// <summary>Start of a shortcut with Control in a text.</summary>
    private const string ControlText = "Ctrl+";

    /// <summary>Start of a shortcut with Command in a text.</summary>
    private const string CommandText = "Cmd+";

    /// <summary>Modifiers that start a command.</summary>
    private const KeyModifiers Primary = KeyModifiers.Control | KeyModifiers.Meta;

    /// <summary>Shortcuts that macOS uses itself with Command: it searches, changes the application, hides it and signs out. They stay on Control there.</summary>
    private static readonly KeyGesture[] Taken =
    [
        new(Key.Space, KeyModifiers.Control),
        new(Key.Space, KeyModifiers.Control | KeyModifiers.Shift),
        new(Key.Tab, KeyModifiers.Control),
        new(Key.H, KeyModifiers.Control),
        new(Key.Q, KeyModifiers.Control | KeyModifiers.Shift),
    ];

    /// <summary>Texts of the shortcuts that macOS uses itself.</summary>
    private static readonly string[] TakenTexts = Array.ConvertAll(Taken, static gesture => Text(gesture, false));

    /// <summary>Gets the modifier that shows a section of a page together with a digit. On macOS, Option and a digit type characters such as [ and }.</summary>
    internal static KeyModifiers SectionModifier => OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Alt;

    /// <summary>Reports whether Control or Command is held. Alt Gr types characters such as } and @ and is no command, although Windows reports it as Control and Alt.</summary>
    /// <param name="modifiers">Held modifiers.</param>
    /// <returns>Whether a command modifier is held.</returns>
    internal static bool IsCommand(KeyModifiers modifiers) => (modifiers & Primary) != 0 && (modifiers & KeyModifiers.Alt) == 0;

    /// <summary>Replaces Command by Control, so that both can be compared with one shortcut.</summary>
    /// <param name="modifiers">Held modifiers.</param>
    /// <returns>Modifiers without Command.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static KeyModifiers Common(KeyModifiers modifiers) => (modifiers & KeyModifiers.Meta) == 0 ? modifiers : (modifiers & ~KeyModifiers.Meta) | KeyModifiers.Control;

    /// <summary>Selects the shortcut that a menu of macOS shows.</summary>
    /// <param name="gesture">Shortcut with Control.</param>
    /// <returns>The shortcut with Command, unless macOS uses that itself.</returns>
    internal static KeyGesture ForMac(KeyGesture gesture) =>
        (gesture.KeyModifiers & KeyModifiers.Control) == 0 || Array.IndexOf(Taken, gesture) >= 0
            ? gesture
            : new(gesture.Key, (gesture.KeyModifiers & ~KeyModifiers.Control) | KeyModifiers.Meta);

    /// <summary>Reports whether a key removes something outside of texts. The key with this name on the keyboard of a Mac is the one that other systems call Backspace.</summary>
    /// <param name="key">Pressed key.</param>
    /// <returns>Whether it is the key.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool IsDelete(Key key) => key is Key.Delete || (key is Key.Back && OperatingSystem.IsMacOS());

    /// <summary>Compares pressed keys with a shortcut.</summary>
    /// <param name="gesture">Shortcut.</param>
    /// <param name="key">Pressed key.</param>
    /// <param name="modifiers">Held modifiers.</param>
    /// <returns>Whether they match.</returns>
    internal static bool Matches(KeyGesture gesture, Key key, KeyModifiers modifiers)
    {
        const KeyModifiers secondary = KeyModifiers.Alt | KeyModifiers.Shift;
        return (gesture.Key == key || (gesture.Key is Key.Delete && IsDelete(key)))
            && (gesture.KeyModifiers & Primary) != 0 == ((modifiers & Primary) != 0)
            && (gesture.KeyModifiers & secondary) == (modifiers & secondary);
    }

    /// <summary>Describes a shortcut.</summary>
    /// <param name="gesture">Shortcut.</param>
    /// <returns>Display text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Text(KeyGesture gesture) => Text(gesture, OperatingSystem.IsMacOS());

    /// <summary>Describes a shortcut.</summary>
    /// <param name="gesture">Shortcut.</param>
    /// <param name="isMac">Whether the keyboard is the one of a Mac.</param>
    /// <returns>Display text.</returns>
    internal static string Text(KeyGesture gesture, bool isMac)
    {
        var parts = new List<string>();
        if ((gesture.KeyModifiers & Primary) != 0)
        {
            parts.Add("Ctrl");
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
        return Local(string.Join('+', parts), isMac);
    }

    /// <summary>Names the keys in a text as they are printed on the keyboard of this system.</summary>
    /// <param name="text">Text with the names of Windows and Linux, such as "Undo (Ctrl+Z)".</param>
    /// <returns>The text for this system.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Local(string text) => Local(text, OperatingSystem.IsMacOS());

    /// <summary>Names the keys in a text as they are printed on a keyboard.</summary>
    /// <param name="text">Text with the names of Windows and Linux.</param>
    /// <param name="isMac">Whether the keyboard is the one of a Mac.</param>
    /// <returns>The text for this keyboard.</returns>
    internal static string Local(string text, bool isMac)
    {
        if (!isMac)
        {
            return text;
        }

        var start = text.IndexOf(ControlText, StringComparison.Ordinal);
        while (start >= 0)
        {
            var isTaken = Array.Exists(TakenTexts, shortcut => IsAt(text, start, shortcut));
            text = isTaken ? text : $"{text[..start]}{CommandText}{text[(start + ControlText.Length)..]}";
            start = text.IndexOf(ControlText, start + 1, StringComparison.Ordinal);
        }

        return text.Replace("Alt+", "Option+", StringComparison.Ordinal);
    }

    /// <summary>Reports whether a complete shortcut is at a place of a text.</summary>
    /// <param name="text">Text.</param>
    /// <param name="start">Place.</param>
    /// <param name="shortcut">Shortcut.</param>
    /// <returns>Whether it is there and no longer key name follows, such as "Home" for "H".</returns>
    private static bool IsAt(string text, int start, string shortcut)
    {
        var end = start + shortcut.Length;
        return text.AsSpan(start).StartsWith(shortcut, StringComparison.Ordinal) && (end == text.Length || !char.IsLetterOrDigit(text[end]));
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
