// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Input;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Tests.Views;

namespace ReactiveDB.UI.Tests.Shell;

/// <summary>Checks shortcuts on the keyboards of Windows, Linux and macOS.</summary>
public sealed class GestureTests
{
    /// <summary>Modifiers that Windows reports for the Alt Gr key.</summary>
    private const KeyModifiers AltGr = KeyModifiers.Control | KeyModifiers.Alt;

    /// <summary>Alt Gr types characters, such as } with 0 and @ with Q on a German keyboard, and never starts a command.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AltGrIsNoCommand()
    {
        await Assert.That(Gestures.IsCommand(KeyModifiers.Control)).IsTrue();
        await Assert.That(Gestures.IsCommand(KeyModifiers.Meta | KeyModifiers.Shift)).IsTrue();
        await Assert.That(Gestures.IsCommand(AltGr)).IsFalse();
        await Assert.That(Gestures.IsCommand(AltGr | KeyModifiers.Shift)).IsFalse();
        await Assert.That(Gestures.Matches(new(Key.D0, KeyModifiers.Control), Key.D0, AltGr)).IsFalse();
        await Assert.That(Gestures.Matches(new(Key.Up, KeyModifiers.Alt), Key.Up, AltGr)).IsFalse();
    }

    /// <summary>No command of the application is started by Alt Gr.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CommandsLeaveAltGr() => Interface.RunAsync(static async view =>
    {
        var problems = new List<string>();
        foreach (var command in view.Shell.Commands.All)
        {
            if (command.Gesture is { } gesture && (command.Matches(gesture.Key, AltGr) || command.Matches(gesture.Key, AltGr | KeyModifiers.Shift)))
            {
                problems.Add(command.Id);
            }
        }

        await Assert.That(string.Join(' ', problems)).IsEmpty();
    });

    /// <summary>Texts name the keys of a Mac there, and keep Control for what macOS does itself with Command.</summary>
    /// <param name="text">Text with the keys of Windows and Linux.</param>
    /// <param name="expected">Text on a Mac.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("Undo (Ctrl+Z)", "Undo (Cmd+Z)")]
    [Arguments("Ctrl+Up and Ctrl+Down", "Cmd+Up and Cmd+Down")]
    [Arguments("Ctrl+F or Ctrl+H", "Cmd+F or Ctrl+H")]
    [Arguments("Ctrl+Home", "Cmd+Home")]
    [Arguments("Ctrl+Space", "Ctrl+Space")]
    [Arguments("Ctrl+Shift+Space", "Ctrl+Shift+Space")]
    [Arguments("Ctrl+Page Down or Ctrl+Tab", "Cmd+Page Down or Ctrl+Tab")]
    [Arguments("Ctrl+Shift+Q", "Ctrl+Shift+Q")]
    [Arguments("Ctrl+Shift+H", "Cmd+Shift+H")]
    [Arguments("Alt+Up or Alt+Down", "Option+Up or Option+Down")]
    [Arguments("Close customers", "Close customers")]
    public async Task TextsNameKeysOfMac(string text, string expected)
    {
        await Assert.That(Gestures.Local(text, true)).IsEqualTo(expected);
        await Assert.That(Gestures.Local(text, false)).IsEqualTo(text);
    }

    /// <summary>Shortcuts and menus name the keys of a Mac there.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ShortcutsNameKeysOfMac()
    {
        await Assert.That(Gestures.Text(new(Key.S, KeyModifiers.Control | KeyModifiers.Shift), true)).IsEqualTo("Cmd+Shift+S");
        await Assert.That(Gestures.Text(new(Key.F, KeyModifiers.Alt | KeyModifiers.Shift), true)).IsEqualTo("Option+Shift+F");
        await Assert.That(Gestures.Text(new(Key.Tab, KeyModifiers.Control), true)).IsEqualTo("Ctrl+Tab");
        await Assert.That(Gestures.ForMac(new(Key.C, KeyModifiers.Control))).IsEqualTo(new(Key.C, KeyModifiers.Meta));
        await Assert.That(Gestures.ForMac(new(Key.H, KeyModifiers.Control))).IsEqualTo(new(Key.H, KeyModifiers.Control));
        await Assert.That(Gestures.ForMac(new(Key.Enter, KeyModifiers.Alt))).IsEqualTo(new(Key.Enter, KeyModifiers.Alt));
    }

    /// <summary>Command works like Control, also together with other keys.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CommandWorksLikeControl()
    {
        await Assert.That(Gestures.Common(KeyModifiers.Meta | KeyModifiers.Shift)).IsEqualTo(KeyModifiers.Control | KeyModifiers.Shift);
        await Assert.That(Gestures.Common(KeyModifiers.Alt)).IsEqualTo(KeyModifiers.Alt);
        await Assert.That(Gestures.Matches(new(Key.S, KeyModifiers.Control), Key.S, KeyModifiers.Meta)).IsTrue();
        await Assert.That(Gestures.IsDelete(Key.Back)).IsEqualTo(OperatingSystem.IsMacOS());
    }
}
