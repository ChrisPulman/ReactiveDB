// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Features;
using ReactiveDB.UI.Tests.Features.Design;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Features.Model;

/// <summary>Follows what uses an entry.</summary>
public sealed class DependentsViewTests
{
    /// <summary>A table that two views use, one of which another view uses.</summary>
    private const string Script = """
        CREATE TABLE people(id INTEGER PRIMARY KEY);
        CREATE VIEW adults AS SELECT id FROM people;
        CREATE VIEW members AS SELECT id FROM people;
        CREATE VIEW seniors AS SELECT id FROM adults;
        """;

    /// <summary>Text above what uses the table.</summary>
    private const string Uses = "2 entries use people.";

    /// <summary>Text above what uses the first view.</summary>
    private const string Followed = "1 entry uses adults.";

    /// <summary>An answer that arrives after the user selected another entry does not replace the list.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LateAnswersKeepTheSelection() => Interface.RunAsync(static async view =>
    {
        var session = await DesignWindow.OpenHeldAsync(view, Script);
        await DesignWindow.RunAsync(view, ModelFeature.Uses, session, new(CatalogKind.Table, "people", DesignWindow.Schema));
        var dialog = await DesignWindow.DialogAsync(view);
        var list = Interface.Find<ListBox>(dialog);
        await Assert.That(DesignWindow.Texts(dialog)).Contains(Uses);
        var reading = session.Hold(nameof(ISchemaCatalog.DependentsAsync));
        Interface.Press(view, PhysicalKey.ArrowRight, RawInputModifiers.Alt);
        await Interface.UntilAsync(() => reading.IsReached);
        Interface.Press(view, PhysicalKey.ArrowDown);
        await Assert.That(list.SelectedIndex).IsEqualTo(1);
        reading.Open();
        await Interface.UntilAsync(() => view.Shell.Work.Items.Value.Count == 0);
        await Assert.That((list.SelectedIndex, DesignWindow.Texts(dialog).Contains(Uses, StringComparison.Ordinal))).IsEqualTo((1, true));

        // A request that is made twice is one step, so that one step leads back.
        Interface.Press(view, PhysicalKey.ArrowUp);
        reading = session.Hold(nameof(ISchemaCatalog.DependentsAsync));
        Interface.Press(view, PhysicalKey.ArrowRight, RawInputModifiers.Alt);
        Interface.Press(view, PhysicalKey.ArrowRight, RawInputModifiers.Alt);
        reading.Open();
        await Interface.UntilAsync(() => DesignWindow.Texts(dialog).Contains(Followed, StringComparison.Ordinal) && view.Shell.Work.Items.Value.Count == 0);
        Interface.Press(view, PhysicalKey.ArrowLeft, RawInputModifiers.Alt);
        await Assert.That(DesignWindow.Texts(dialog)).Contains(Uses);
        Interface.Press(view, PhysicalKey.Escape);
        await Interface.UntilAsync(() => !view.Shell.Dialogs.IsOpen);
    });

    /// <summary>An answer that arrives after the user went on to a button leaves the keyboard there, and otherwise it goes to the new list.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LateAnswersLeaveTheKeyboard() => Interface.RunAsync(static async view =>
    {
        var session = await DesignWindow.OpenHeldAsync(view, Script);
        await DesignWindow.RunAsync(view, ModelFeature.Uses, session, new(CatalogKind.Table, "people", DesignWindow.Schema));
        var dialog = await DesignWindow.DialogAsync(view);
        var list = Interface.Find<ListBox>(dialog);
        var follow = Interface.Find<Button>(dialog, static button => Interface.NameOf(button) == "What uses this one?");
        await Assert.That(follow.Focus()).IsTrue();
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => DesignWindow.Texts(dialog).Contains(Followed, StringComparison.Ordinal));
        await Assert.That(list.IsKeyboardFocusWithin).IsTrue();
        Interface.Press(view, PhysicalKey.ArrowLeft, RawInputModifiers.Alt);
        await Assert.That(DesignWindow.Texts(dialog)).Contains(Uses);

        var reading = session.Hold(nameof(ISchemaCatalog.DependentsAsync));
        Interface.Press(view, PhysicalKey.ArrowRight, RawInputModifiers.Alt);
        await Interface.UntilAsync(() => reading.IsReached);
        var cancel = Interface.Find<Button>(dialog, static button => Interface.NameOf(button) == "Cancel");
        while (!cancel.IsFocused)
        {
            var before = Interface.Focused(view);
            Interface.Press(view, PhysicalKey.Tab);
            await Assert.That(Interface.Focused(view)).IsNotSameReferenceAs(before);
        }

        reading.Open();
        await Interface.UntilAsync(() => DesignWindow.Texts(dialog).Contains(Followed, StringComparison.Ordinal));
        await Assert.That(cancel.IsFocused).IsTrue();
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => !view.Shell.Dialogs.IsOpen);
        await Assert.That(view.Shell.Pages.Items).IsEmpty();
    });
}
