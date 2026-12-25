// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Features.Sources;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Views;

namespace ReactiveDB.UI.Tests.Shell;

/// <summary>Checks that a closed source gives its rows back, even while menus, list rows or pages still know it.</summary>
public sealed class SourceReleaseTests
{
    /// <summary>Clean-ups after which everything that is not needed must be gone.</summary>
    private const int Attempts = 10;

    /// <summary>Commands that open pages of a source.</summary>
    private static readonly string[] _pages = ["open-source", "new-query", "ask-question", "show-diagram"];

    /// <summary>A closed database file is not kept in memory by the object that described it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ClosedFilesAreReleased()
    {
        using var directory = new TemporaryDirectory();
        var session = await SourceFactory.OpenDatabaseAsync(directory.File("shop.dbrx"), new NativeOpenOptions { Create = true }, CancellationToken.None);
        var rows = Rows(session);
        await session.DisposeAsync();
        await Assert.That(session.File).IsNull();
        await Assert.That(() => session.Snapshot).Throws<ObjectDisposedException>();
        await Assert.That(await IsReleasedAsync(rows)).IsTrue();
        await session.DisposeAsync();
        GC.KeepAlive(session);
    }

    /// <summary>Pages, menus and the list of sources do not keep the rows of a closed source.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task ClosedSourcesAreReleased() => Interface.RunAsync(static async view =>
    {
        var shell = view.Shell;
        var session = (NativeSession)await SampleShop.CreateAsync(1, CancellationToken.None);
        var rows = Rows(session);
        await shell.Sources.AddAsync(session, null);
        foreach (var command in _pages)
        {
            await shell.Commands.RunAsync(command, new(shell, session));
        }

        var menu = shell.Commands.ContextMenu(new(shell, session));
        await shell.Pages.CloseAsync([.. shell.Pages.Items]);
        await session.DisposeAsync();
        await Assert.That(await IsReleasedAsync(rows)).IsTrue();
        GC.KeepAlive(menu);
        GC.KeepAlive(session);
    });

    /// <summary>Follows the present rows of a database without keeping them.</summary>
    /// <param name="session">Database.</param>
    /// <returns>A reference that ends with the rows.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference Rows(NativeSession session) => new(session.Snapshot);

    /// <summary>Waits until nothing needs an object anymore.</summary>
    /// <param name="reference">Object.</param>
    /// <returns>Whether it is gone.</returns>
    private static async Task<bool> IsReleasedAsync(WeakReference reference)
    {
        var memory = new ProcessMemory();
        for (var attempt = 0; attempt < Attempts && reference.IsAlive; attempt++)
        {
            memory.Compact();
            await Task.Delay(TimeSpan.FromMilliseconds(Attempts));
        }

        return !reference.IsAlive;
    }
}
