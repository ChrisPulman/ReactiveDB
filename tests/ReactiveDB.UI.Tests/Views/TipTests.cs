// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Checks that tooltips are never in the way.</summary>
public sealed class TipTests
{
    /// <summary>Width and height of the window.</summary>
    private const double Size = 400;

    /// <summary>Long explanation of a button.</summary>
    private const string Explanation = "Shows the rows of the other table that use this value";

    /// <summary>At the lower edge there is no space below a button. Its tooltip opens elsewhere and never takes the click.</summary>
    /// <param name="horizontal">Place of the button.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(HorizontalAlignment.Left)]
    [Arguments(HorizontalAlignment.Right)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ClicksPassAtTheEdge(HorizontalAlignment horizontal) => Interface.RunAsync(async _ =>
    {
        var clicks = 0;
        var button = Build.Action("Rows", Explanation, () => clicks++);
        (button.VerticalAlignment, button.HorizontalAlignment) = (VerticalAlignment.Bottom, horizontal);
        var window = new Window { Content = button, Width = Size, Height = Size };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var point = button.TranslatePoint(new Rect(button.Bounds.Size).Center, window)!.Value;
        window.MouseMove(point);
        ToolTip.SetIsOpen(button, true);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        await Assert.That(ToolTip.GetIsOpen(button)).IsTrue();
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        await Assert.That(clicks).IsEqualTo(1);
        window.Close();
    });

    /// <summary>A key closes the tooltip at the pointer, because the user now looks at what the key opens.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task KeysCloseTips() => Interface.RunAsync(static async view =>
    {
        var button = Interface.Find<Button>(view, static button => Interface.NameOf(button) == "New");
        TopLevel.GetTopLevel(view)!.MouseMove(button.TranslatePoint(new Rect(button.Bounds.Size).Center, view)!.Value);
        ToolTip.SetIsOpen(button, true);
        Dispatcher.UIThread.RunJobs();
        await Assert.That(ToolTip.GetIsOpen(button)).IsTrue();
        Interface.Press(view, PhysicalKey.F1);
        await Assert.That(ToolTip.GetIsOpen(button)).IsFalse();
    });
}
