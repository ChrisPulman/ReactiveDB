// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Threading;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Links;

namespace ReactiveDB.UI.Tests.Features.Links;

/// <summary>Checks the lists of the share section.</summary>
public sealed class LinkTableTests
{
    /// <summary>Text that needs more space than its column has at first.</summary>
    private const string Long = "Failed: it took longer than the limit of 30 seconds";

    /// <summary>Width that shows at least most of the long text.</summary>
    private const double Wide = 220;

    /// <summary>Width of the window.</summary>
    private const double WindowWidth = 800;

    /// <summary>Height of the window.</summary>
    private const double WindowHeight = 400;

    /// <summary>A column grows for a longer text, also when the list was hidden or never shown before.</summary>
    /// <param name="isHidden">Whether the texts arrive while another list is shown.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FitsLongerTexts(bool isHidden) => Interface.RunAsync(async _ =>
    {
        const string done = "OK";
        using var table = LinkTable.Create("Requests", "Nothing was asked yet.", ["Client", "Result"], static _ => { });
        var window = new Window { Content = table, Width = WindowWidth, Height = WindowHeight };
        table.IsVisible = !isHidden;
        window.Show();
        table.Show([["Ada", done]]);
        Dispatcher.UIThread.RunJobs();
        table.Show([["Ada", done], ["Bob", Long]]);
        Dispatcher.UIThread.RunJobs();
        table.Show([["Ada", done], ["Bob", Long], ["Bob", done]]);
        table.IsVisible = true;
        await Interface.UntilAsync(() => table.Grid.Bounds.Width > 0);
        await Assert.That(table.Grid.Columns.Width(1)).IsGreaterThan(Wide);
        window.Close();
    });

    /// <summary>The selection and the position follow the rows when new ones arrive before them. A list at its top stays there.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FollowsRowsThatMove() => Interface.RunAsync(static async _ =>
    {
        const int many = 100;
        const int chosen = 4;
        const int added = 3;
        using var table = LinkTable.Create("Requests", "Nothing was asked yet.", ["Request"], static _ => { });
        var window = new Window { Content = table, Width = WindowWidth, Height = WindowHeight };
        window.Show();
        table.Show(Rows(many));
        Dispatcher.UIThread.RunJobs();
        table.Grid.Select(chosen, 0);
        table.Show(Rows(many + added), added: added);
        await Assert.That(table.Selected).IsEqualTo(chosen + added);
        await Assert.That(table.Grid.Offset.Y).IsEqualTo(0);
        var (_, last) = table.Grid.VisibleRows;
        table.Grid.Select(last + chosen, 0);
        var offset = table.Grid.Offset.Y;
        await Assert.That(offset).IsGreaterThan(0);
        table.Show(Rows(many + added + 1), added: 1);
        await Assert.That(table.Selected).IsEqualTo(last + chosen + 1);
        await Assert.That(table.Grid.Offset.Y - offset).IsEqualTo(table.Grid.RowHeight);
        window.Close();

        static object?[][] Rows(int count)
        {
            var rows = new object?[count][];
            for (var row = 0; row < count; row++)
            {
                rows[row] = [$"request {count - row}"];
            }

            return rows;
        }
    });

    /// <summary>The keyboard goes to a button that can be used while the list is empty.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FocusesUsableButton() => Interface.RunAsync(static async _ =>
    {
        const string clear = "Clear";
        using var table = LinkTable.Create(
            "Answers",
            "Nothing was answered yet.",
            ["Answer"],
            static _ => { },
            new("Show details", "Show the answer", static _ => { }) { Applies = static _ => true },
            new(clear, "Forget the answers", static _ => { }));
        var window = new Window { Content = table };
        window.Show();
        table.FocusRows();
        await Assert.That(FocusFinder.Current(table) is Button { Content: clear }).IsTrue();
        window.Close();
    });
}
