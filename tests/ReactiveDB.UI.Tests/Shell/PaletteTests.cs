// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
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

    /// <summary>Entry that contains the shared word.</summary>
    private const string Usual = "orders one";

    /// <summary>Longer entry that contains the shared word.</summary>
    private const string Weaker = "orders of today";

    /// <summary>Text shown while nothing was found yet.</summary>
    private const string Searching = "Searching…";

    /// <summary>Enter chooses the entry that the user has seen marked, when the results of a slow search took its place only a moment before. A later Enter chooses the best match.</summary>
    /// <param name="isEarly">Whether nobody can have noticed the results yet.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EnterMeansTheEntryThatWasSeen(bool isEarly) => Interface.RunAsync(async view =>
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var chosen = CommandPalette.ChooseAsync(view.Shell, Title, [Entry(Weaker)], async (text, _) =>
        {
            await gate.Task;
            return [Entry(text)];
        });
        var list = Interface.Find<PaletteView>(view);
        list.ReactionTime = isEarly ? TimeSpan.FromHours(1) : TimeSpan.Zero;
        Interface.Type(view, Shared);
        var seen = list.Shown[0];
        gate.SetResult();
        await Interface.UntilAsync(() => list.Shown.Count == 1 + 1);
        var best = list.Shown[0];
        await Assert.That(best.Title).IsEqualTo(Shared);
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That(await chosen).IsSameReferenceAs(isEarly ? seen : best);
    });

    /// <summary>A click chooses the row that was pressed, although better matches arrive before the release.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PressedRowIsChosen() => Interface.RunAsync(static async view =>
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var search = Task.CompletedTask;
        var chosen = CommandPalette.ChooseAsync(view.Shell, Title, [Entry(Weaker)], (_, _) =>
        {
            var found = FindAsync();
            search = found;
            return found;
        });
        var list = Interface.Find<PaletteView>(view);
        Interface.Type(view, Shared);
        var seen = list.Shown[0];
        await Interface.UntilAsync(() => !search.IsCompleted);
        var mouse = HeldMouse.Press(Interface.Find<ListBoxItem>(list));
        gate.SetResult();
        await Interface.UntilAsync(() => search.IsCompleted);
        await Task.Yield();
        mouse.Release();
        await Interface.UntilAsync(() => chosen.IsCompleted);
        await Assert.That(await chosen).IsSameReferenceAs(seen);

        async Task<IReadOnlyList<PaletteEntry>> FindAsync()
        {
            await gate.Task;
            return [Entry(Shared)];
        }
    });

    /// <summary>Late results do not move the selection away from the choice that the user has selected with the arrow keys.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LateResultsKeepTheSelection() => Interface.RunAsync(static async view =>
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var isSearching = false;
        var chosen = CommandPalette.ChooseAsync(view.Shell, Title, [Entry(Usual), Entry("orders two"), Entry("orders three")], async (text, _) =>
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

    /// <summary>The marked choice in the list keeps the keyboard when late results move it, and the next key works.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LateResultsKeepTheKeyboard() => Interface.RunAsync(static async view =>
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var chosen = CommandPalette.ChooseAsync(view.Shell, Title, [Entry(Usual), Entry("orders two"), Entry("orders three")], async (text, _) =>
        {
            await gate.Task;
            return [Entry(text)];
        });
        var list = Interface.Find<PaletteView>(view);
        list.ReactionTime = TimeSpan.FromHours(1);
        Interface.Type(view, Shared);
        Interface.Draw();
        await Assert.That(Interface.Find<ListBoxItem>(list).Focus()).IsTrue();
        Interface.Press(view, PhysicalKey.ArrowDown);
        var expected = list.Shown[1];
        gate.SetResult();
        await Interface.UntilAsync(() => list.Shown.Count == 4);
        await Assert.That(Interface.Focused(view)?.DataContext).IsSameReferenceAs(expected);
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That(await chosen).IsSameReferenceAs(expected);
    });

    /// <summary>A click right after late results came does not choose the one that took the place of an earlier row, and a later click does. Results below the earlier rows disturb nobody.</summary>
    /// <param name="moves">Whether the results take the place of the earlier row.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EarlyClickChoosesNoOtherRow(bool moves) => Interface.RunAsync(async view =>
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var chosen = CommandPalette.ChooseAsync(view.Shell, Title, [Entry(moves ? Weaker : Shared)], async (_, _) =>
        {
            await gate.Task;
            return [Entry(moves ? Shared : Weaker)];
        });
        var list = Interface.Find<PaletteView>(view);
        list.ReactionTime = TimeSpan.FromHours(1);
        Interface.Type(view, Shared);
        gate.SetResult();
        await Interface.UntilAsync(() => list.Shown.Count == 1 + 1);
        var first = list.Shown[0];
        await Assert.That(first.Title).IsEqualTo(Shared);
        var closed = Interface.Find<DialogLayer>(view).Closed;
        Interface.Click(Interface.Find<ListBoxItem>(list));
        await Assert.That(closed.IsCompleted).IsEqualTo(!moves);
        if (moves)
        {
            list.ReactionTime = TimeSpan.Zero;
            Interface.Click(Interface.Find<ListBoxItem>(list));
        }

        await Assert.That(await chosen).IsSameReferenceAs(first);
    });

    /// <summary>A click on the scroll bar of the list chooses nothing.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ScrollBarChoosesNothing() => Interface.RunAsync(static async view =>
    {
        const int many = 100;
        var entries = new PaletteEntry[many];
        for (var index = 0; index < many; index++)
        {
            entries[index] = Entry($"orders {index}");
        }

        var chosen = CommandPalette.ChooseAsync(view.Shell, Title, entries);
        Interface.Draw();
        var list = Interface.Find<PaletteView>(view);
        Interface.Click(Interface.Find<ScrollBar>(list, static bar => bar is { Orientation: Orientation.Vertical, IsEffectivelyVisible: true }));
        await Assert.That(Interface.Find<DialogLayer>(view).Closed.IsCompleted).IsFalse();
        view.Shell.Dialogs.Dismiss();
        await Assert.That(await chosen).IsNull();
    });

    /// <summary>The list does not say that nothing matches while a search still runs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RunningSearchIsNamed() => Interface.RunAsync(static async view =>
    {
        const string nothing = "Nothing matches.";
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var chosen = CommandPalette.ChooseAsync(view.Shell, Title, [Entry(Usual)], async (_, _) =>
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
