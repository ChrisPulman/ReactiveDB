// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Checks the shortcuts that menus show.</summary>
public sealed class MenuKeyTests
{
    /// <summary>Menus name the keys as they are written on a keyboard and in the guide.</summary>
    /// <param name="key">Key.</param>
    /// <param name="modifiers">Held keys.</param>
    /// <param name="text">Expected text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Key.Enter, KeyModifiers.Alt, "Alt+Enter")]
    [Arguments(Key.Enter, KeyModifiers.Control, "Ctrl+Enter")]
    [Arguments(Key.OemQuestion, KeyModifiers.Control, "Ctrl+/")]
    [Arguments(Key.S, KeyModifiers.Control | KeyModifiers.Shift, "Ctrl+Shift+S")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MenusNameTheKeys(Key key, KeyModifiers modifiers, string text) => Interface.RunAsync(async view =>
    {
        var gesture = new KeyGesture(key, modifiers);
        var item = new MenuItem { Header = "Entry", InputGesture = gesture };
        var menu = new ContextMenu { ItemsSource = new[] { item } };
        menu.Open(view);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var shown = Interface.Find<TextBlock>(item, static block => block.Name == "PART_InputGestureText");
        await Assert.That(shown.Text).IsEqualTo(OperatingSystem.IsMacOS() ? Gestures.ForMac(gesture).ToString("p", null) : text);
        await Assert.That(Gestures.Text(gesture)).IsEqualTo(Gestures.Local(text));
        menu.Close();
    });
}
