// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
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

    /// <summary>The keyboard, a held button and a selected text stay when a part is read again. The page takes the keyboard when the part has nothing to press any more.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PartsKeepTheKeyboard() => Interface.RunAsync(static async _ =>
    {
        const string old = "Old";
        const string known = "Known";
        var content = new OverviewContent { Findings = [Finding(old), Finding(known)], Facts = [new("Place", "/data/shop.dbrx")] };
        var actions = new NoActions();
        var part = OverviewPartView.Create(new("Health", _ => Task.FromResult(content)), actions);
        var window = new Window { Content = part, Width = HalfWidth };
        window.Show();
        await part.LoadAsync(CancellationToken.None);
        window.UpdateLayout();
        await Assert.That(Show(part, known).Focus()).IsTrue();
        content = content with { Findings = [Finding(known), Finding("New")] };
        await part.LoadAsync(CancellationToken.None);
        await Assert.That(Interface.Focused(part)).IsSameReferenceAs(Show(part, known));

        // The button that is pressed stays until it is released, and then it does its work.
        var button = Show(part, known);
        var point = button.TranslatePoint(new Rect(button.Bounds.Size).Center, window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        await part.LoadAsync(CancellationToken.None);
        window.MouseUp(point, MouseButton.Left);
        await Assert.That(actions.Report).IsEqualTo(known);
        await Interface.UntilAsync(() => !ReferenceEquals(Show(part, known), button));

        var path = Interface.Find<SelectableTextBlock>(part);
        await Assert.That(path.Focus()).IsTrue();
        path.SelectAll();
        await part.LoadAsync(CancellationToken.None);
        var shown = Interface.Find<SelectableTextBlock>(part);
        await Assert.That(shown).IsNotSameReferenceAs(path);
        await Assert.That(shown.SelectedText).IsEqualTo("/data/shop.dbrx");

        content = new();
        await part.LoadAsync(CancellationToken.None);
        await Assert.That(actions.HasKeyboard).IsTrue();
        window.Close();
    });

    /// <summary>Creates a remark with a button.</summary>
    /// <param name="title">Title and identity of the list that the button shows.</param>
    /// <returns>The remark.</returns>
    private static AdminFinding Finding(string title) => new(FindingLevel.Warning, title, "Look at the list.") { Report = title };

    /// <summary>Finds the button of a remark.</summary>
    /// <param name="part">Part.</param>
    /// <param name="title">Title of the remark.</param>
    /// <returns>The button.</returns>
    private static Button Show(OverviewPartView part, string title)
    {
        part.UpdateLayout();
        return Interface.Find<Button>(part, button => Interface.NameOf(button) == $"Show: {title}");
    }

    /// <summary>Page without lists and commands.</summary>
    private sealed class NoActions : IOverviewActions
    {
        /// <summary>Gets a value indicating whether the page has got the keyboard.</summary>
        internal bool HasKeyboard { get; private set; }

        /// <summary>Gets the list that was shown last, or null.</summary>
        internal string? Report { get; private set; }

        /// <inheritdoc/>
        public void Focus() => HasKeyboard = true;

        /// <inheritdoc/>
        public void ShowReport(string report) => Report = report;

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
