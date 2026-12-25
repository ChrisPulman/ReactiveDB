// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using ReactiveDB.UI.Data.Admin;
using ReactiveDB.UI.Tests.Features.Design;
using ReactiveDB.UI.Views.Admin;

namespace ReactiveDB.UI.Tests.Views.Admin;

/// <summary>Checks the framed parts of an overview.</summary>
public sealed class OverviewPartTests
{
    /// <summary>Width of a part that shares its line with another one.</summary>
    private const double HalfWidth = 480;

    /// <summary>Titles of the columns of a small list are complete, because the name gives way to them.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TitlesAreComplete() => Interface.RunAsync(static async _ =>
    {
        var table = new AdminTable(
            [new(AdminNames.Name), new(AdminNames.Size, AdminFormat.Size), new("Encoding"), new("Character type"), new("Sort order")],
            [["a_database_with_a_long_name_for_the_archive", 1, "UTF8", "en_US.UTF-8", "en_US.UTF-8"]]);
        var part = OverviewPartView.Create(new("Databases", _ => Task.FromResult(new OverviewContent { Table = table })), new NoActions());
        var window = new Window { Content = part, Width = HalfWidth };
        window.Show();
        await part.LoadAsync(CancellationToken.None);
        window.UpdateLayout();
        foreach (var column in table.Columns)
        {
            var title = Interface.Find<TextBlock>(part, text => text.Text == column.Title);
            var shown = title.Bounds.Width;
            title.Measure(Size.Infinity);
            await Assert.That(shown + 1).IsGreaterThanOrEqualTo(title.DesiredSize.Width - title.Margin.Right).Because(column.Title);
        }

        window.Close();
    });

    /// <summary>Names and short texts of a small list are complete. A column without room for it is only in the complete list.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NamesStayReadable() => Interface.RunAsync(static async _ =>
    {
        const long size = 17_196_646;
        const int version = 160;
        var table = new AdminTable(
            [new(AdminNames.Name), new(AdminNames.Size, AdminFormat.Size), new("State"), new("Recovery model"), new("Compatibility", AdminFormat.Id)],
            [["tempdb", size, "ONLINE", "SIMPLE", version], ["archive1", size, "OFFLINE", "FULL", version]]);
        var part = OverviewPartView.Create(new("Databases", _ => Task.FromResult(new OverviewContent { Table = table })), new NoActions());
        var window = new Window { Content = part, Width = HalfWidth };
        window.Show();
        await part.LoadAsync(CancellationToken.None);
        window.UpdateLayout();
        foreach (var shown in (string[])["tempdb", "archive1", "ONLINE", "OFFLINE", "16.4 MiB", "Recovery model"])
        {
            var text = Interface.Find<TextBlock>(part, text => text.Text == shown);
            var width = text.Bounds.Width;
            text.Measure(Size.Infinity);
            await Assert.That(width + 1).IsGreaterThanOrEqualTo(text.DesiredSize.Width - text.Margin.Right).Because(shown);
        }

        await Assert.That(DesignWindow.Texts(part)).DoesNotContain("Compatibility");
        window.Close();
    });

    /// <summary>Page without lists and commands.</summary>
    private sealed class NoActions : IOverviewActions
    {
        /// <inheritdoc/>
        public void ShowReport(string report)
        {
        }

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public string? TitleOf(string command) => null;

        /// <inheritdoc/>
        public void RunCommand(string command)
        {
        }

        /// <inheritdoc/>
        public void Run(AdminAction action, AdminRow row)
        {
        }
    }
}
