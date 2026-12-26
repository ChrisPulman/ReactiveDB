// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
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

    /// <summary>The keyboard returns to the place where the user was, and not to the editor, when the function reference is closed without an insertion.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ReferenceReturnsTheKeyboard() => QueryWindow.RunAsync(string.Empty, static async window =>
    {
        var filter = Filter(window);
        await Assert.That(filter.Focus()).IsTrue();
        _ = window.Shell.Commands.RunAsync("function-reference", new(window.Shell, window.Page.Session, null, window.Page));
        await Views.Interface.UntilAsync(() => window.Shell.Dialogs.IsOpen && window.Shows("Functions of "));
        window.Shell.Dialogs.Dismiss();
        await Views.Interface.UntilAsync(() => !window.Shell.Dialogs.IsOpen);
        Dispatcher.UIThread.RunJobs();
        Views.Interface.Type(window.View, "a");
        await Assert.That(filter.Text).IsEqualTo("a");
        await Assert.That(window.Page.Sql).IsEmpty();
    });

    /// <summary>The keyboard stays where the user has continued while a long script is arranged.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LongFormatLeavesTheKeyboard() => QueryWindow.RunAsync(string.Empty, static async window =>
    {
        const int statements = 20_000;
        var script = string.Concat(Enumerable.Repeat("select 1 as n;\n", statements));
        var filter = Filter(window);
        window.Press(script, PhysicalKey.F, RawInputModifiers.Alt | RawInputModifiers.Shift);
        await Assert.That(filter.Focus()).IsTrue();
        Views.Interface.Type(window.View, "a");
        await Views.Interface.UntilAsync(() => window.Page.Sql != script);
        await Assert.That(filter.IsFocused).IsTrue();
        Views.Interface.Type(window.View, "b");
        await Assert.That(filter.Text).IsEqualTo("ab");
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

    /// <summary>Finds the input that filters the explorer.</summary>
    /// <param name="window">Application with an editor.</param>
    /// <returns>The input.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static TextBox Filter(QueryWindow window) => Views.Interface.Find<TextBox>(Views.Interface.Find<UI.Views.ExplorerView>(window.View));
}
