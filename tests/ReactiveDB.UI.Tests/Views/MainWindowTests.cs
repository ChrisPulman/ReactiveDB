// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Tests the size with which the main window starts.</summary>
public sealed class MainWindowTests
{
    /// <summary>Part of the screen above the bar with the running programs.</summary>
    private static readonly Size Space = Size.Parse("1280,672");

    /// <summary>Title bar and borders of Windows.</summary>
    private static readonly Size Frame = Size.Parse("16,39");

    /// <summary>The window fits together with its title bar and borders on a laptop with 1920 x 1080 pixels and a scale of 150 %.</summary>
    /// <param name="width">Width of the previous run, or zero.</param>
    /// <param name="height">Height of the previous run, or zero.</param>
    /// <param name="expectedWidth">Width of the content.</param>
    /// <param name="expectedHeight">Height of the content.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0, 0, 1180, 633)]
    [Arguments(3000, 2000, 1264, 633)]
    [Arguments(900, 500, 900, 500)]
    public async Task StartsInsideTheScreen(double width, double height, double expectedWidth, double expectedHeight)
    {
        await Assert.That(MainWindow.SizeFor(new(width, height), Space, Frame)).IsEqualTo(new(expectedWidth, expectedHeight));
        await Assert.That(MainWindow.SizeFor(new(expectedWidth, expectedHeight), Size.Infinity, default)).IsEqualTo(new(expectedWidth, expectedHeight));
    }
}
