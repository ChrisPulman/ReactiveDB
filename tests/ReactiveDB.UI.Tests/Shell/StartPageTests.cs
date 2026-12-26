// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Shell;

/// <summary>Checks that the start page leaves the user at the same button when a source opens or closes.</summary>
public sealed class StartPageTests
{
    /// <summary>Name of the first file without its extension.</summary>
    private const string FirstName = "first";

    /// <summary>Name of the second file without its extension.</summary>
    private const string SecondName = "second";

    /// <summary>Accessible name of the first recent file.</summary>
    private const string First = "Open first.db, /data/first.db";

    /// <summary>Accessible name of the second recent file.</summary>
    private const string Second = "Open second.db, /data/second.db";

    /// <summary>The keyboard stays at its recent file, also when another one appears above it, and goes to the neighbor when the file leaves the list.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task KeyboardStaysAtItsFile() => Interface.RunAsync(static settings => settings with { Recent = [File(FirstName), File(SecondName)] }, static async (_, view) =>
    {
        var button = Find(view, Second);
        await Assert.That(button.Focus()).IsTrue();
        view.Shell.Settings.Update(static settings => settings with { Recent = [File("third"), .. settings.Recent] });
        await Assert.That(Interface.Focused(view)).IsNotSameReferenceAs(button);
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(Find(view, Second));
        view.Shell.Sources.Added.OnNext(new FakeSession("other"));
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(Find(view, Second));
        view.Shell.Settings.Update(static settings => settings with { Recent = [File("third"), File(FirstName)] });
        await Assert.That(FocusFinder.IsWithin(Interface.Find<StartPage>(view))).IsTrue();
        await Assert.That(Interface.NameOf((Button)Interface.Focused(view)!)).IsNotEqualTo("Open");
    });

    /// <summary>A click on a button counts, although the page is created again between the press and the release.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task HeldButtonWorks() => Interface.RunAsync(static settings => settings with { Recent = [File(FirstName)] }, static async (_, view) =>
    {
        var button = Interface.Find<Button>(view, static button => Interface.NameOf(button) == "Remove first.db from this list");
        var window = TopLevel.GetTopLevel(view)!;
        var point = button.TranslatePoint(new Rect(button.Bounds.Size).Center, window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        view.Shell.Settings.Update(static settings => settings with { Recent = [File(SecondName), .. settings.Recent] });
        window.MouseUp(point, MouseButton.Left);
        await Interface.UntilAsync(() => view.Shell.Settings.State.Value.Recent.Count == 1);
        await Assert.That(view.Shell.Settings.State.Value.Recent[0]).IsEqualTo(File(SecondName));
        await Interface.UntilAsync(() => FindOrNull(view, Second) is not null && FindOrNull(view, First) is null);
    });

    /// <summary>A click does not reach the recent file that has just come under the pointer, because another source has opened, and a later click does.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EarlyClickReachesNoOtherFile() => Interface.RunAsync(static settings => settings with { Recent = [File(FirstName)] }, static async (_, view) =>
    {
        const string remove = "Remove first.db from this list";
        var (page, settings) = (Interface.Find<StartPage>(view), view.Shell.Settings);
        page.ReactionTime = TimeSpan.FromHours(1);
        settings.Update(static settings => settings.WithRecent(File(SecondName)));
        Interface.Click(view, remove);
        await Assert.That(settings.State.Value.Recent.Count).IsEqualTo(1 + 1);
        page.ReactionTime = TimeSpan.Zero;
        Interface.Click(view, remove);
        await Assert.That(settings.State.Value.Recent.Count).IsEqualTo(1);
    });

    /// <summary>Creates a recent file.</summary>
    /// <param name="name">Name without extension.</param>
    /// <returns>The file, which does not exist.</returns>
    private static RecentSource File(string name) => new(string.Empty, $"/data/{name}.db");

    /// <summary>Finds a button of the page.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="name">Accessible name.</param>
    /// <returns>The button.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Button Find(MainView view, string name) => Interface.Find<Button>(view, button => Interface.NameOf(button) == name);

    /// <summary>Looks for a button of the page.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="name">Accessible name.</param>
    /// <returns>The button, or null.</returns>
    private static Button? FindOrNull(MainView view, string name)
    {
        foreach (var visual in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(view))
        {
            if (visual is Button button && Interface.NameOf(button) == name)
            {
                return button;
            }
        }

        return null;
    }
}
