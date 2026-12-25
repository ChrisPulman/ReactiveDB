// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Features.Sources;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Data.Editing;
using ReactiveDB.UI.Tests.Views;

namespace ReactiveDB.UI.Tests.Shell;

/// <summary>Checks that a closed source gives its rows back, even while menus, list rows or pages still know it.</summary>
public sealed class SourceReleaseTests
{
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
        await ReleasedAsync(rows);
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
        await ReleasedAsync(rows);
        GC.KeepAlive(menu);
        GC.KeepAlive(session);
    });

    /// <summary>A source that opens after the user has given up is closed and not shown.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LateSourceIsClosed()
    {
        var (wanted, late) = (new FakeSession("shop"), new FakeSession("stock"));
        await Assert.That(await SourceList.AcceptAsync(wanted, CancellationToken.None)).IsSameReferenceAs(wanted);
        await Assert.That(async () => await SourceList.AcceptAsync(late, new(true))).Throws<OperationCanceledException>();
        await Assert.That(wanted.IsDisposed).IsFalse();
        await Assert.That(late.IsDisposed).IsTrue();
    }

    /// <summary>A source that opens although its operation was canceled in the status bar is closed and not shown.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task CanceledSourceIsNotShown() => Interface.RunAsync(static async view =>
    {
        var shell = view.Shell;
        var session = new FakeSession("late");
        var gate = new TaskCompletionSource<IDataSession>(TaskCreationOptions.RunContinuationsAsynchronously);
        var opening = shell.Sources.OpenAsync("Opening late", _ => gate.Task, null);
        shell.Work.Items.Value[^1].Cancel();
        gate.SetResult(session);
        await Assert.That(await opening).IsNull();
        await Assert.That(session.IsDisposed).IsTrue();
        await Assert.That(shell.Sources.Items).IsEmpty();
        await Assert.That(shell.Work.Latest.Value.Text).IsEqualTo("Canceled: Opening late.");
    });

    /// <summary>Follows the present rows of a database without keeping them.</summary>
    /// <param name="session">Database.</param>
    /// <returns>A reference that ends with the rows.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference Rows(NativeSession session) => new(session.Snapshot);

    /// <summary>Waits until nothing needs an object anymore.</summary>
    /// <param name="reference">Object.</param>
    /// <returns>Completion when it is gone. Work that was canceled can still need it for a moment.</returns>
    private static Task ReleasedAsync(WeakReference reference)
    {
        var memory = new ProcessMemory();
        return Eventually.HoldsAsync(() =>
        {
            memory.Compact();
            return !reference.IsAlive;
        });
    }
}
