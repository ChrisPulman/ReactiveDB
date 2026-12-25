// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Features.Tables;

/// <summary>Tests of the window for a complete value while a file is chosen or read. The file is chosen when a test wants it to.</summary>
[NotInParallel]
public sealed class ValueDialogTests
{
    /// <summary>Column with a text.</summary>
    private const string Name = "name";

    /// <summary>Text of the file.</summary>
    private const string Content = "from a file";

    /// <summary>Name of the file, which a test creates or not.</summary>
    private const string FileName = "value.txt";

    /// <summary>Button that takes the value over.</summary>
    private const string Use = "Use this value";

    /// <summary>A file that is still being chosen becomes the value, although the window was confirmed before.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LateFileBecomesTheValue() => RunAsync(static async (page, chosen, path) =>
    {
        await File.WriteAllTextAsync(path, Content);
        var dialog = await page.DialogAsync();
        Interface.Click(dialog, Use);
        await Assert.That(page.Shell.Dialogs.IsOpen).IsTrue();
        chosen.SetResult(path);
        await page.ClosedAsync();
        await Assert.That(page.Text(0, Name)).IsEqualTo(Content);
    });

    /// <summary>A file that cannot be read keeps the window open and says why, although the window was confirmed before.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MissingFileKeepsTheWindow() => RunAsync(static async (page, chosen, path) =>
    {
        var dialog = await page.DialogAsync();
        Interface.Click(dialog, Use);
        chosen.SetResult(path);
        var use = Interface.Find<Button>(dialog, static button => AutomationProperties.GetName(button) == Use);
        await Interface.UntilAsync(() => use.IsEnabled);
        await Assert.That(page.Shell.Dialogs.IsOpen).IsTrue();
        await Assert.That(Interface.Find<TextBlock>(dialog, static block => block.IsEffectivelyVisible && block.Text?.Contains(FileName, StringComparison.Ordinal) is true).Text).IsNotNull();
        Interface.Click(dialog, Use);
        await page.ClosedAsync();
        await Assert.That(page.Text(0, Name)).IsEqualTo("name 0");
    });

    /// <summary>Runs a check in which a file is being chosen for the first name.</summary>
    /// <param name="check">Check, which receives the page, the choice and a path where no file exists.</param>
    /// <returns>Completion of the check.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task RunAsync(Func<TablePage, TaskCompletionSource<string?>, string, Task> check) => Interface.RunWithFilesAsync(async (view, directory) =>
    {
        var chosen = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        view.Shell.Files.Chooser = _ => chosen.Task;
        var page = await TablePage.OpenAsync(view, new SlowSession(1) { Editor = new PlainEditor() }, new(CatalogKind.Table, SlowSession.Table, null));
        page.Select(0, Name);
        page.Press(PhysicalKey.F2, RawInputModifiers.Shift);
        Interface.Click(await page.DialogAsync(), "Load from file…");
        await check(page, chosen, directory.File(FileName));
    });
}
