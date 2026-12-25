// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Views;

namespace ReactiveDB.UI.Tests.Shell;

/// <summary>Checks that a page never shows the content of another connection.</summary>
public sealed class PageOwnerTests
{
    /// <summary>Two connections to one database have the same name, but can have different users and modes. Each one gets its own page.</summary>
    /// <param name="command">Command that opens a page.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ask-question")]
    [Arguments("guided-tasks")]
    [Arguments("find-value")]
    [Arguments("show-diagram")]
    [Arguments("new-table")]
    [Arguments("new-query")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EveryConnectionHasItsOwnPage(string command) => Interface.RunAsync(async view =>
    {
        await using var scope = await ServerScope.CreateFileAsync();
        _ = await scope.Session.ExecuteAsync("CREATE TABLE items (id INTEGER PRIMARY KEY, name TEXT)", CancellationToken.None);
        await using var other = await scope.AnotherAsync();
        var shell = view.Shell;
        foreach (var session in new IDataSession[] { scope.Session, other, scope.Session })
        {
            await shell.Commands.RunAsync(command, new(shell, session));
            await Assert.That(shell.Pages.Current?.Session).IsSameReferenceAs(session);
        }
    });
}
