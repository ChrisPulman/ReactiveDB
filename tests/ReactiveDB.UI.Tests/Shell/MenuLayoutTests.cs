// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Shell;

/// <summary>Checks that long menus stay short enough to read.</summary>
public sealed class MenuLayoutTests
{
    /// <summary>Commands of one large group.</summary>
    private const int Large = 6;

    /// <summary>Commands of a small group.</summary>
    private const int Small = 2;

    /// <summary>Text that stands for a line between groups.</summary>
    private const string Line = "-";

    /// <summary>A short menu lists every command, with a line between groups.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ShortMenusAreFlat() => Interface.RunAsync(static async _ =>
    {
        var items = MenuLayout.Arrange([.. Commands(CommandGroup.Query, Large, 0), .. Commands(CommandGroup.Design, 1, 0)]);
        await Assert.That(Text(items)).IsEqualTo("Query 0|Query 1|Query 2|Query 3|Query 4|Query 5|-|Design 0");
    });

    /// <summary>A long menu keeps the main commands and small groups, and moves the others into submenus.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LongMenusFold() => Interface.RunAsync(static async _ =>
    {
        var items = MenuLayout.Arrange(
        [
            .. Commands(CommandGroup.Open, 1, 0),
            .. Commands(CommandGroup.Query, Large, 1),
            .. Commands(CommandGroup.Design, Large, 0),
            .. Commands(CommandGroup.Transfer, Large, 0),
            .. Commands(CommandGroup.Names, Small, 0),
        ]);
        await Assert.That(Text(items)).IsEqualTo("Open 0|-|Query 0|Queries[5]|Design[6]|Import and export[6]|-|Names 0|Names 1");
    });

    /// <summary>An empty menu stays empty.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EmptyMenusStayEmpty() => Interface.RunAsync(static async _ => await Assert.That(MenuLayout.Arrange([])).IsEmpty());

    /// <summary>A long title ends early, so that the shortcuts of the other entries stay inside the menu, and the tooltip shows all of it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LongTitlesEndEarly() => Interface.RunAsync(static async view =>
    {
        const string title = "Undo: UPDATE products SET unit_price = 1 WHERE id < 10";
        var commands = view.Shell.Commands;
        commands.Register(new AppCommand("long-title", title, CommandGroup.Query, static _ => { }) { Places = CommandPlaces.ColumnMenu, Tip = "Explanation" });
        var items = commands.Menu(CommandPlaces.ColumnMenu, view.Shell.Target);
        var item = (MenuItem)items.Find(static item => item is MenuItem { Header: string text } && text.StartsWith("Undo", StringComparison.Ordinal))!;
        await Assert.That(item.Header as string).IsEqualTo("Undo: UPDATE products SET unit__price = 1…");
        await Assert.That(ToolTip.GetTip(item) as string).IsEqualTo($"{title}{Environment.NewLine}Explanation");
    });

    /// <summary>A long source keeps its end, because two servers can differ only in the port or the user.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LongSourcesKeepTheirEnd() => Interface.RunAsync(static async view =>
    {
        const string title = "PostgreSQL · ware_house, db.example.com:5433, reports";
        var commands = view.Shell.Commands;
        commands.AddEntries(CommandPlaces.OpenMenu, static () => [new(title, string.Empty, Icons.Server, static () => Task.CompletedTask)]);
        var items = commands.Menu(CommandPlaces.OpenMenu, view.Shell.Target);
        var item = (MenuItem)items.Find(static item => item is MenuItem { Header: string text } && text.StartsWith("PostgreSQL", StringComparison.Ordinal))!;
        await Assert.That(item.Header as string).IsEqualTo("PostgreSQL · ware__ho…le.com:5433, reports");
        await Assert.That(ToolTip.GetTip(item) as string).IsEqualTo(title);
    });

    /// <summary>Creates commands of a group.</summary>
    /// <param name="group">Group.</param>
    /// <param name="count">Number of commands.</param>
    /// <param name="main">Number of commands that stay visible.</param>
    /// <returns>Commands with their items.</returns>
    private static List<(AppCommand Command, MenuItem Item)> Commands(CommandGroup group, int count, int main)
    {
        var commands = new List<(AppCommand Command, MenuItem Item)>(count);
        for (var index = 0; index < count; index++)
        {
            var title = $"{group} {index}";
            commands.Add((new(title, title, group, static _ => { }) { IsMain = index < main }, new() { Header = title }));
        }

        return commands;
    }

    /// <summary>Describes a menu in one line.</summary>
    /// <param name="items">Menu.</param>
    /// <returns>Titles, with the number of commands after a submenu.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Text(List<Control> items) =>
        string.Join('|', items.ConvertAll(static item => item switch
        {
            MenuItem { ItemsSource: List<Control> { Count: var count }, Header: var header } => $"{header}[{count}]",
            MenuItem { Header: var header } => $"{header}",
            _ => Line,
        }));
}
