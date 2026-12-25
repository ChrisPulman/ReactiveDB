// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Threading;

namespace ReactiveDB.UI.Tests.Features.Queries;

/// <summary>Checks the commands and inputs above an editor.</summary>
public sealed class EditorCommandsTests
{
    /// <summary>The function reference offers an example only for a function that has one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OffersExamplesThatExist() => QueryWindow.RunAsync(string.Empty, static async window =>
    {
        _ = window.Shell.Commands.RunAsync("function-reference", new(window.Shell, window.Page.Session, null, window.Page));
        await Views.Interface.UntilAsync(() => window.Shell.Dialogs.IsOpen && window.Shows("Functions of "));
        var search = Views.Interface.Find<TextBox>(window.Shell.Dialogs);
        var open = Views.Interface.Find<Button>(window.Shell.Dialogs, static button => button.Content is "Open example");
        search.Text = "current_query_id";
        await Views.Interface.UntilAsync(() => window.Shows("1 function"));
        await Assert.That(open.IsEnabled).IsTrue();
        search.Text = "enum_range_boundary";
        await Views.Interface.UntilAsync(() => window.Shows("Enumerations"));
        await Assert.That(open.IsEnabled).IsFalse();
        search.Text = "no function has this name";
        Dispatcher.UIThread.RunJobs();
        await Assert.That(open.IsEnabled).IsFalse();
        window.Shell.Dialogs.Dismiss();
    });

    /// <summary>The button with further commands stays at the end when the list of schemas appears.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FurtherCommandsStayLast() => QueryWindow.RunAsync("CREATE SCHEMA archive", static async window =>
    {
        var bar = window.Query.Bar;
        await Views.Interface.UntilAsync(() => bar.Children[^(1 + 1)] is ComboBox { IsVisible: true });
        await Assert.That(bar.Children[^1]).IsTypeOf<Button>();
    });
}
