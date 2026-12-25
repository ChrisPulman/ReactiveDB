// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Tests.Views;

namespace ReactiveDB.UI.Tests.Features.Tables;

/// <summary>Checks what stays in memory after table pages were closed.</summary>
[NotInParallel]
public sealed class TableReleaseTests
{
    /// <summary>Pages that are opened one after the other.</summary>
    private const int Pages = 4;

    /// <summary>Rows of the table.</summary>
    private const int Total = 1000;

    /// <summary>A closed page keeps neither its rows nor its changes, although the application and the source stay open.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ClosedPagesAreReleased() => Interface.RunAsync(static async view =>
    {
        var session = new SlowSession(Total);
        var closed = new List<WeakReference>();
        for (var index = 0; index < Pages; index++)
        {
            closed.AddRange(await UseAsync(view, session));
        }

        // The window can still refer to the page that was visible last.
        await Interface.UntilAsync(() => Alive(closed) <= closed.Count / Pages);
    });

    /// <summary>Opens a table, uses it and closes it.</summary>
    /// <param name="view">Window.</param>
    /// <param name="session">Source.</param>
    /// <returns>References that do not keep the page.</returns>
    private static async Task<List<WeakReference>> UseAsync(UI.Views.MainView view, IDataSession session)
    {
        var page = await TablePage.OpenAsync(view, session, new(CatalogKind.Table, SlowSession.Table, null));
        page.Select(0, "name");
        page.Press(PhysicalKey.Enter, RawInputModifiers.Alt);
        page.Layout.Find.Text = "name";
        await page.SettleAsync();
        List<WeakReference> references = [new(page.Section), new(page.Rows), new(page.Grid)];
        _ = await page.Shell.Pages.CloseAsync(page.Shell.Pages.Current!);
        return references;
    }

    /// <summary>Counts objects that are still in use.</summary>
    /// <param name="references">References.</param>
    /// <returns>Number of objects.</returns>
    private static int Alive(List<WeakReference> references)
    {
        _ = GC.GetTotalMemory(true);
        var count = 0;
        foreach (var reference in references)
        {
            count += reference.IsAlive ? 1 : 0;
        }

        return count;
    }
}
