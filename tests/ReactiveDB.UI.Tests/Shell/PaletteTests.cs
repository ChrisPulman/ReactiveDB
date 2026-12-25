// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Tests.Features.Transfer;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Shell;

/// <summary>Checks the list of commands while a slow search still runs.</summary>
public sealed class PaletteTests
{
    /// <summary>Title of the palette.</summary>
    private const string Title = "Search";

    /// <summary>Number of the second source in memory.</summary>
    private const int GoodNumber = 2;

    /// <summary>Text that every choice contains.</summary>
    private const string Shared = "orders";

    /// <summary>Text that only the slow search finds.</summary>
    private const string Rare = "zebra";

    /// <summary>Text shown while nothing was found yet.</summary>
    private const string Searching = "Searching…";

    /// <summary>Late results do not move the selection away from the choice that the user has selected with the arrow keys.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LateResultsKeepTheSelection() => Interface.RunAsync(static async view =>
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var isSearching = false;
        var chosen = CommandPalette.ChooseAsync(view.Shell, Title, [Entry("orders one"), Entry("orders two"), Entry("orders three")], async (text, _) =>
        {
            isSearching = true;
            await gate.Task;
            return [Entry(text)];
        });
        Interface.Type(view, Shared);
        Interface.Press(view, PhysicalKey.ArrowDown);
        Interface.Press(view, PhysicalKey.ArrowDown);
        await Interface.UntilAsync(() => isSearching);
        var list = Interface.Find<PaletteView>(view);
        var expected = list.Shown[2];
        gate.SetResult();
        await Interface.UntilAsync(() => list.Shown.Count == 4);
        await Assert.That(list.Shown[0].Title).IsEqualTo(Shared);
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That(await chosen).IsSameReferenceAs(expected);
    });

    /// <summary>The list does not say that nothing matches while a search still runs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RunningSearchIsNamed() => Interface.RunAsync(static async view =>
    {
        const string nothing = "Nothing matches.";
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var chosen = CommandPalette.ChooseAsync(view.Shell, Title, [Entry("orders one")], async (_, _) =>
        {
            await gate.Task;
            return [];
        });
        Interface.Type(view, Rare);
        await Assert.That(FormKeys.Shows(view, Searching)).IsTrue();
        await Assert.That(FormKeys.Shows(view, nothing)).IsFalse();
        gate.SetResult();
        await Interface.UntilAsync(() => FormKeys.Shows(view, nothing));
        Interface.Press(view, PhysicalKey.Escape);
        await Assert.That(await chosen).IsNull();
    });

    /// <summary>The Enter key chooses what a slow search finds later, once, when nothing is listed yet. Text that is typed after the key takes it back.</summary>
    /// <param name="types">Whether the user types more after the key.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EnterWaitsForTheSearch(bool types) => Interface.RunAsync(async view =>
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var searched = string.Empty;
        var chosen = CommandPalette.ChooseAsync(view.Shell, Title, [Entry(Shared)], async (text, _) =>
        {
            searched = text;
            await gate.Task;
            return [Entry(text)];
        });
        Interface.Type(view, Rare);

        // The search starts with the key, and not after the pause.
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That(searched).IsEqualTo(Rare);
        Interface.Press(view, PhysicalKey.Enter);
        if (types)
        {
            Interface.Type(view, "s");
        }

        gate.SetResult();
        if (types)
        {
            var list = Interface.Find<PaletteView>(view);
            await Interface.UntilAsync(() => list.Shown is [{ Title: "zebras" }]);
            await Assert.That(chosen.IsCompleted).IsFalse();
            Interface.Press(view, PhysicalKey.Enter);
        }

        await Assert.That((await chosen)?.Title).IsEqualTo(types ? "zebras" : Rare);
    });

    /// <summary>A source that fails or opens during a search does not hide what the other sources have.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FailingSourceHidesNoOther() => Interface.RunAsync(static async view =>
    {
        var shell = view.Shell;
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (slow, good, late) = (SourceFactory.CreateMemory(1), SourceFactory.CreateMemory(GoodNumber), SourceFactory.CreateMemory(GoodNumber + 1));
        await shell.Sources.AddAsync(slow, null);
        await shell.Sources.AddAsync(good, null);
        var isSearching = false;
        var searches = new Dictionary<IDataSession, CatalogSearch> { [slow] = Fail, [good] = Search };
        shell.Search = searches.GetValueOrDefault;
        var showing = CommandPalette.ShowAsync(shell);
        Interface.Type(view, Rare);
        await Interface.UntilAsync(() => Volatile.Read(ref isSearching));
        await shell.Sources.AddAsync(late, null);
        gate.SetException(new InvalidOperationException("The source was closed."));
        var list = Interface.Find<PaletteView>(view);
        await Interface.UntilAsync(() => list.Shown is [.., { Title: Rare }]);
        Interface.Press(view, PhysicalKey.Escape);
        await showing;

        async IAsyncEnumerable<CatalogItem> Fail(string text, int limit, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            Volatile.Write(ref isSearching, true);
            await gate.Task.WaitAsync(cancellationToken);
            yield return new(CatalogKind.Table, $"{text}{limit}");
        }

        static async IAsyncEnumerable<CatalogItem> Search(string text, int limit, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.Yield();
            cancellationToken.ThrowIfCancellationRequested();
            if (limit > 0)
            {
                yield return new(CatalogKind.Table, text);
            }
        }
    });

    /// <summary>Creates a choice that does nothing.</summary>
    /// <param name="title">Title.</param>
    /// <returns>The choice.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static PaletteEntry Entry(string title) => new(title, string.Empty, Icons.Command, static () => Task.CompletedTask);
}
