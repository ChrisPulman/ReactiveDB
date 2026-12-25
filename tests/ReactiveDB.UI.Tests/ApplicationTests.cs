// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using ReactiveDB.UI.Tests.Views;

namespace ReactiveDB.UI.Tests;

/// <summary>Tests what the operating system shows for the application.</summary>
public sealed class ApplicationTests
{
    /// <summary>The menu of macOS names this application and leads to its settings, and does not describe the library that draws the windows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SystemMenuBelongsToTheApplication() => Interface.RunAsync(static async _ =>
    {
        var application = Application.Current!;
        await Assert.That(application.Name).IsEqualTo("ReactiveDB");
        var items = NativeMenu.GetMenu(application)!.Items;
        await Assert.That(items.Count).IsEqualTo(1);
        await Assert.That(((NativeMenuItem)items[0]).Header).IsEqualTo("Settings…");
    });
}
