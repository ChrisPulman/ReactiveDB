// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data.Admin;
using ReactiveDB.UI.State.Admin;
using ReactiveDB.UI.Tests.Features.Admin;
using ReactiveDB.UI.Views.Admin;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Checks lists whose selected row disappears.</summary>
public sealed class GridReleaseTests
{
    /// <summary>Identity and title of the list.</summary>
    private const string Probe = "probe";

    /// <summary>Row that remains.</summary>
    private const string Second = "second";

    /// <summary>Last row.</summary>
    private const string Third = "third";

    /// <summary>When the selected row disappears, no other row takes its place, and an arrow key selects the row that is there now.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DisappearedRowSelectsNothing()
    {
        using var directory = new TemporaryDirectory();
        await Interface.RunAsync(async view =>
        {
            string[] names = ["first", Second, Third];
            var session = await AdminPage.CreateAsync(view.Shell, directory.File("shop.dbrx"));
            view.Shell.SourceSections.Add(new(Probe, Probe, int.MaxValue, static target => target.Session is not null, context => ReportSection.Create(context, [Report()])));
            var section = (ReportSection)view.Shell.OpenSource(session, Probe)!.Current!;
            await Interface.UntilAsync(() => section.Rows.Count == names.Length);
            var grid = Interface.Find<UI.Views.ResultGrid>(section.View);
            Interface.Focus(grid);
            grid.Select(0, 0);
            names = [Second, Third];
            section.Refresh();
            await Interface.UntilAsync(() => !section.IsLoading && section.Rows.Count == names.Length);
            await Assert.That(grid.Current).IsNull();
            Interface.Press(view, PhysicalKey.ArrowDown);
            await Assert.That(section.Rows[grid.Current!.Value.Row].Values[0]).IsEqualTo(Second);

            // A new filter is a wish of the user, so its first row is selected.
            Interface.Find<TextBox>(section.View, static box => box.PlaceholderText == "Filter").Text = Third;
            await Interface.UntilAsync(() => section.Rows.Count == 1);
            await Assert.That(section.Rows[grid.Current!.Value.Row].Values[0]).IsEqualTo(Third);

            AdminReport Report() => new(Probe, Probe, "Lists names.", (_, _) => Task.FromResult(new AdminTable([new("Name")], Array.ConvertAll(names, static name => new object?[] { name }))));
        });
    }

    /// <summary>Numbers that say how many have separators for thousands. Numbers that name something, and texts, stay as they are.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CountsHaveSeparators()
    {
        const string text = "1234567";
        const long number = 1_234_567;
        var rows = new AdminRows();
        rows.Replace(new([new("Rows"), new("Session", AdminFormat.Id), new("Name")], [[number, number, text]]));
        await Assert.That(rows.Write(0, number)).IsEqualTo(AdminText.Format(number, AdminFormat.Text));
        await Assert.That(rows.Write(0, number)).IsNotEqualTo(text);
        await Assert.That(rows.Write(1, number)).IsNull();
        await Assert.That(rows.Write(1 + 1, text)).IsNull();
    }
}
