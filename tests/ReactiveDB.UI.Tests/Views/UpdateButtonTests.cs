// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;
using ReactiveDB.UI.Updates;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Checks that desktop updates remain reachable in the global toolbar.</summary>
public sealed class UpdateButtonTests
{
    /// <summary>Reported download progress.</summary>
    private const int Progress = 42;

    /// <summary>Smallest supported window height.</summary>
    private const double SmallHeight = 420;

    /// <summary>Downloading updates stay visible at both supported toolbar layouts.</summary>
    /// <param name="width">Window width.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(640D)]
    [Arguments(1180D)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task UpdateStaysVisible(double width) => Interface.RunAsync(async view =>
    {
        var control = Find<UpdateButton>(view)!;
        await Assert.That(control).IsNotNull();
        await Assert.That(control.IsVisible).IsFalse();
        view.Shell.Updates!.Report("99.0.0", Progress);
        Interface.Resize(view, width, SmallHeight);
        await Assert.That(control.IsVisible).IsTrue();
        await Assert.That(control.Bounds.Width > 0).IsTrue();
        var button = Find<Button>(control)!;
        await Assert.That(button).IsNotNull();
        await Assert.That(button.Focusable).IsTrue();
        await Assert.That(AutomationProperties.GetName(button)).IsEqualTo("Update");
        await Assert.That(ToolTip.GetTip(button)?.ToString()?.Contains($"{Progress}%", StringComparison.Ordinal)).IsTrue();
        await Assert.That(control.Bounds.Right <= width).IsTrue();
    });

    /// <summary>Old settings without an update field still opt into automatic checking.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AutomaticCheckingDefaultsOn() => await Assert.That(ReactiveDB.UI.State.Settings.Default.AutomaticUpdates).IsTrue();

    /// <summary>Finds a control in the visual tree without allocating a filtered sequence.</summary>
    /// <typeparam name="T">Requested control type.</typeparam>
    /// <param name="root">Visual root.</param>
    /// <returns>The first matching control, or null.</returns>
    private static T? Find<T>(Avalonia.Visual root)
        where T : Control
    {
        foreach (var child in root.GetVisualDescendants())
        {
            if (child is T control)
            {
                return control;
            }
        }

        return null;
    }
}
