// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Shell;

/// <summary>Checks pages that are made of sections.</summary>
public sealed class SectionPageTests
{
    /// <summary>First section.</summary>
    private const string First = "first";

    /// <summary>Second section.</summary>
    private const string Second = "second";

    /// <summary>Section that applies to views only.</summary>
    private const string ViewsOnly = "views";

    /// <summary>Position of the second section.</summary>
    private const int SecondOrder = 2;

    /// <summary>Table of the page.</summary>
    private static readonly CatalogItem Table = new(CatalogKind.Table, "t", "main");

    /// <summary>Sections appear in order, are created when they are shown, and are reached with the keyboard.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ShowsSectionsOnDemand() => Interface.RunAsync(static async view =>
    {
        var (page, created) = Open(view, null);
        await Assert.That(string.Join(' ', created.Keys)).IsEqualTo(First);
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(created[First].View);
        Interface.Press(view, PhysicalKey.Digit2, (RawInputModifiers)Gestures.SectionModifier);
        await Assert.That(page.Current).IsSameReferenceAs(created[Second]);
        await Assert.That(created[First].IsShown).IsFalse();
        await Assert.That(created[First].View.IsVisible).IsFalse();
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(created[Second].View);
        await Assert.That(created[Second].Context.Item).IsEqualTo(Table);
        created[Second].Context.Go(First);
        await Assert.That(created[First].IsShown).IsTrue();
        await Assert.That(created.ContainsKey(ViewsOnly)).IsFalse();
        await Assert.That(view.Shell.OpenTable(page.Session, Table)).IsSameReferenceAs(page);
        await Assert.That(page.Current).IsSameReferenceAs(created[First]);
        _ = view.Shell.OpenTable(page.Session, Table, Second);
        await Assert.That(page.Current).IsSameReferenceAs(created[Second]);
    });

    /// <summary>A page starts with the requested section, and is not opened when no section applies.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task StartsWithRequestedSection() => Interface.RunAsync(static async view =>
    {
        var (_, created) = Open(view, Second);
        await Assert.That(string.Join(' ', created.Keys)).IsEqualTo(Second);
        var source = new FakeSession("other");
        view.Shell.SourceSections.Clear();
        await Assert.That(view.Shell.OpenSource(source)).IsNull();
    });

    /// <summary>A changed section marks the tab, is shown while it asks, and keeps the page open.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ChangedSectionKeepsPageOpen() => Interface.RunAsync(static async view =>
    {
        var (page, created) = Open(view, null);
        var changed = created[First];
        changed.Change();
        await Assert.That(page.Title.Value.IsChanged).IsTrue();
        page.Go(Second);
        await Assert.That(await view.Shell.Pages.CloseAsync(page)).IsFalse();
        await Assert.That(page.Current).IsSameReferenceAs(changed);
        changed.Allows = true;
        await Assert.That(await view.Shell.Pages.CloseAsync(page)).IsTrue();
        await Assert.That(created[First].IsDisposed).IsTrue();
        await Assert.That(created[Second].IsDisposed).IsTrue();
    });

    /// <summary>A page that closes while its sections start again waits for the earlier ones, because the source can close after it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ClosingWaitsForEarlierSections() => Interface.RunAsync(static async view =>
    {
        var (page, created) = Open(view, null);
        var cleanup = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        created[First].Cleanup = cleanup.Task;
        var reopening = page.ReopenAsync(null);
        var closing = view.Shell.Pages.CloseAsync(page);
        await Assert.That((view.Shell.Pages.Items.Count, closing.IsCompleted)).IsEqualTo((0, false));
        cleanup.SetResult();
        await Assert.That(await closing).IsTrue();
        await reopening;
    });

    /// <summary>A section that the user chooses while the others are released stays, and is not released as well.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ChosenSectionStaysWhileOthersClose() => Interface.RunAsync(static async view =>
    {
        var (page, created) = Open(view, null);
        var outdated = created[First];
        var cleanup = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        outdated.Cleanup = cleanup.Task;
        var reopening = page.ReopenAsync(null);
        await Assert.That(outdated.IsDisposed).IsTrue();
        page.Go(Second);
        var chosen = created[Second];
        cleanup.SetResult();
        await reopening;
        await Assert.That(page.Current).IsSameReferenceAs(chosen);
        await Assert.That(chosen.IsDisposed).IsFalse();
        await Assert.That(chosen.IsShown).IsTrue();
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(chosen.View);
    });

    /// <summary>Opens a page with two sections that apply and one that does not.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="section">Section to show, or null.</param>
    /// <returns>The page and the created sections by name.</returns>
    private static (SectionPage Page, Dictionary<string, FakeSection> Created) Open(MainView view, string? section)
    {
        var created = new Dictionary<string, FakeSection>();
        var sections = view.Shell.TableSections;
        sections.Clear();
        sections.Add(Create(Second, SecondOrder, static _ => true));
        sections.Add(Create(ViewsOnly, 0, static target => target.Item?.Kind is CatalogKind.View));
        sections.Add(Create(First, 1, static _ => true));
        return (view.Shell.OpenTable(new FakeSession("source"), Table, section)!, created);

        PageSection Create(string id, int order, Func<CommandTarget, bool> applies) => new(id, id, order, applies, context => created[id] = new(context));
    }
}
