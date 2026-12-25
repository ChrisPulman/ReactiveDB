// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using ReactiveDB.UI.Tests.Shell;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Checks that the guard of a button ignores no key that is meant for it.</summary>
public sealed class KeyGuardTests
{
    /// <summary>A key that was released is not held any more, also when another guard or another window has received the release. The next key works then.</summary>
    /// <param name="isElsewhere">Whether another window receives the release.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ReleasedKeyIsForgotten(bool isElsewhere) => Interface.RunAsync(async view =>
    {
        var clicks = 0;
        var button = Build.Action("Run", "Run", () => clicks++);
        var row = new StackPanel { Children = { button } };
        var (guard, other) = (KeyGuard.Create(row), KeyGuard.Create(button));
        (guard.ReactionTime, other.ReactionTime) = (TimeSpan.Zero, TimeSpan.Zero);
        _ = view.Shell.Pages.Open("page", () => new FakePage("page") { Content = row });
        await Assert.That(button.Focus()).IsTrue();
        var window = (Window)TopLevel.GetTopLevel(view)!;
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        await Assert.That(clicks).IsEqualTo(1);
        if (isElsewhere)
        {
            var files = new Window();
            files.Show();
            files.Activate();
            window.Activate();
            files.Close();
            Interface.Draw();
            _ = button.Focus();
        }
        else
        {
            other.IgnoreHeld();
            window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        }

        guard.IgnoreHeld();
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That(clicks).IsEqualTo(1 + 1);
    });
}
