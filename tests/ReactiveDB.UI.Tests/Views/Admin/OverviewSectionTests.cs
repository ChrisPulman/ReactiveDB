// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Tests.Features.Admin;
using ReactiveDB.UI.Views.Admin;

namespace ReactiveDB.UI.Tests.Views.Admin;

/// <summary>Checks that the commands of the overview stay under the hands of the user when the source is read again.</summary>
public sealed class OverviewSectionTests
{
    /// <summary>Identity of the example.</summary>
    private const string Probe = "probe";

    /// <summary>Second command.</summary>
    private const string Second = "Second";

    /// <summary>The keyboard stays at its command, and a click that is held during the read runs it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CommandsStay()
    {
        using var directory = new TemporaryDirectory();
        await Interface.RunAsync(async view =>
        {
            var shell = view.Shell;
            var (runs, isReady) = (0, false);
            shell.Commands.Register(new AppCommand("first", "First", CommandGroup.Query, static _ => Task.CompletedTask) { Applies = _ => isReady });
            shell.Commands.Register(new AppCommand("second", Second, CommandGroup.Query, _ =>
            {
                runs++;
                return Task.CompletedTask;
            }));
            var session = await AdminPage.CreateAsync(shell, directory.File("shop.dbrx"));
            shell.SourceSections.Add(new(
                Probe,
                "Probe",
                int.MaxValue,
                static target => target.Session is not null,
                static context => OverviewSection.Create(context, new([], new Dictionary<string, IReadOnlyList<AdminReport>>(), ["first", "second"]))));
            var overview = (OverviewSection)shell.OpenSource(session, Probe)!.Current!;
            Interface.Focus(Find(overview));
            isReady = true;
            overview.Refresh();
            await Assert.That(Interface.Focused(view)).IsSameReferenceAs(Find(overview));

            var (window, button) = (TopLevel.GetTopLevel(view)!, Find(overview));
            var point = button.TranslatePoint(new Rect(button.Bounds.Size).Center, window)!.Value;
            window.MouseDown(point, MouseButton.Left);
            isReady = false;
            overview.Refresh();
            await Assert.That(Find(overview)).IsSameReferenceAs(button);
            window.MouseUp(point, MouseButton.Left);
            await Interface.UntilAsync(() => runs == 1);
            await Interface.UntilAsync(() => !ReferenceEquals(Find(overview), button));
        });
    }

    /// <summary>Finds the second command.</summary>
    /// <param name="overview">Overview.</param>
    /// <returns>Its button.</returns>
    private static Button Find(OverviewSection overview)
    {
        overview.View.UpdateLayout();
        return Interface.Find<Button>(overview.View, static button => Interface.NameOf(button) == Second);
    }
}
