// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using ReactiveDB.UI.Tests.Shell;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Checks that a list which is filled again leaves the user at the same entry.</summary>
public sealed class EntryListTests
{
    /// <summary>Entries of a long list.</summary>
    private const int Many = 300;

    /// <summary>Entry that is chosen.</summary>
    private const int Chosen = 200;

    /// <summary>Entry of the refresh that follows, whose text has changed.</summary>
    private const int Shown = 20;

    /// <summary>Largest difference between two places on the screen that are the same.</summary>
    private const double Tolerance = 1;

    /// <summary>First new entry, and the text of one of two entries with the same key.</summary>
    private const string First = "first";

    /// <summary>Second new entry, and the text of the other one.</summary>
    private const string Second = "second";

    /// <summary>Heading in a list.</summary>
    private const string Heading = "Views";

    /// <summary>Entries of a short list.</summary>
    private static readonly string[] Names = ["a", "b", "c", "d"];

    /// <summary>The chosen entry keeps its choice, the keyboard and its place on the screen when entries above it come and go and all texts change. Nobody is told that something was chosen.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ChosenEntryStays() => Interface.RunAsync(static async view =>
    {
        var (list, choices) = (new ListBox(), 0);
        var entries = EntryList<Entry>.Create(list, static entry => entry.Name, () => choices++);
        _ = view.Shell.Pages.Open("page", () => new FakePage("page") { Content = list });
        entries.Fill(Numbers(0, "old"));
        list.SelectedIndex = Chosen;
        list.UpdateLayout();
        Interface.Focus(list.ContainerFromIndex(Chosen)!);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var place = Place(list, Chosen);
        await Assert.That(choices).IsEqualTo(1);
        entries.Fill([new(First, "new"), new(Second, "new"), .. Numbers(1, "new")]);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        await Assert.That(entries.Chosen).IsEqualTo(new($"{Chosen}", "new"));
        await Assert.That(entries.IsLost).IsFalse();
        await Assert.That(list.SelectedIndex).IsEqualTo(Chosen + 1);
        await Assert.That(choices).IsEqualTo(1);
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(list.ContainerFromIndex(Chosen + 1));
        await Assert.That(Math.Abs(Place(list, Chosen + 1) - place)).IsLessThan(Tolerance);
        Interface.Press(view, PhysicalKey.ArrowDown);
        await Assert.That(entries.Chosen!.Name).IsEqualTo($"{Chosen + 1}");
        await Assert.That(choices).IsEqualTo(1 + 1);
    });

    /// <summary>What the user reads without having chosen it stays in place as well, and a list at its start shows new entries.</summary>
    /// <param name="isScrolled">Whether the user has scrolled.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task VisibleEntriesStay(bool isScrolled) => Interface.RunAsync(async view =>
    {
        var list = new ListBox();
        var entries = EntryList<Entry>.Create(list, static entry => entry.Name, static () => { });
        _ = view.Shell.Pages.Open("page", () => new FakePage("page") { Content = list });
        entries.Fill(Numbers(0, "old"));
        var scroll = Interface.Find<ScrollViewer>(list);
        var height = list.ContainerFromIndex(0)!.Bounds.Height;
        scroll.Offset = new(0, isScrolled ? height * Shown : 0);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        entries.Fill([new(First, "new"), new(Second, "new"), .. Numbers(0, "old")]);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        await Assert.That(Math.Abs(Place(list, isScrolled ? Shown + 1 + 1 : 0))).IsLessThan(Tolerance + list.BorderThickness.Top + list.Padding.Top);
        await Assert.That(entries.Chosen).IsNull();
    });

    /// <summary>When the chosen entry is gone, no other one is chosen for the user, and the keyboard waits at its place. The entry is chosen again when it returns.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LostEntryIsNotReplaced() => Interface.RunAsync(static async view =>
    {
        var (list, choices, fills) = (new ListBox(), 0, 0);
        var entries = EntryList<Entry>.Create(list, static entry => entry.Name, () => choices++, () => fills++);
        _ = view.Shell.Pages.Open("page", () => new FakePage("page") { Content = list });
        entries.Fill(Of(Names));
        list.UpdateLayout();
        Interface.Click(list.ContainerFromIndex(1)!);
        entries.Fill(Of("a", "c", "d"));
        await Assert.That(entries.Chosen).IsNull();
        await Assert.That(entries.IsLost).IsTrue();
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(list.ContainerFromIndex(1));
        entries.Fill([]);
        entries.Fill(Of("a", "b", "c", "d"));
        await Assert.That(entries.Chosen!.Name).IsEqualTo("b");
        await Assert.That(entries.IsLost).IsFalse();
        await Assert.That(choices).IsEqualTo(1);
        await Assert.That(fills).IsEqualTo(Names.Length);

        // Another choice of the user counts from then on.
        entries.Fill(Of("a", "c", "d"));
        list.UpdateLayout();
        Interface.Click(list.ContainerFromIndex(1)!);
        entries.Fill(Of(Names));
        await Assert.That(entries.Chosen!.Name).IsEqualTo("c");
    });

    /// <summary>Rows whose entries are the same stay the same controls, and a button in another row passes the keyboard to its successor.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ButtonsInRowsKeepTheKeyboard() => Interface.RunAsync(static async view =>
    {
        var list = new ListBox { ItemTemplate = new FuncDataTemplate<Entry>(static (entry, _) => entry is null ? new Panel() : Buttons()) };
        var entries = EntryList<Entry>.Create(list, static entry => entry.Name, static () => { });
        _ = view.Shell.Pages.Open("page", () => new FakePage("page") { Content = list });
        entries.Fill(Of(Names));
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var same = list.ContainerFromIndex(0);
        Interface.Focus(Interface.Find<Button>(list.ContainerFromIndex(1)!, static button => Interface.NameOf(button) == "Stop"));
        entries.Fill([new("a", string.Empty), new("0", string.Empty), new("b", "changed"), new("c", string.Empty)]);
        await Assert.That(list.ContainerFromIndex(0)).IsSameReferenceAs(same);
        var button = (Button)Interface.Focused(view)!;
        await Assert.That(Interface.NameOf(button)).IsEqualTo("Stop");
        await Assert.That(list.ContainerFromIndex(1 + 1)!.IsVisualAncestorOf(button)).IsTrue();

        static StackPanel Buttons() => new() { Children = { new Button { Content = "Show" }, new Button { Content = "Stop" } } };
    });

    /// <summary>An open drop-down keeps its entries and the keyboard until the user has chosen, and has the new entries afterwards.</summary>
    /// <param name="isOffered">Whether the entry that the user chooses exists afterwards.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OpenDropDownWaits(bool isOffered) => Interface.RunAsync(async view =>
    {
        var (box, choices, fills) = (new ComboBox(), 0, 0);
        AutomationProperties.SetName(box, "Table");
        var entries = EntryList<Entry>.Create(box, static entry => entry.Name, () => choices++, () => fills++);
        _ = view.Shell.Pages.Open("page", () => new FakePage("page") { Content = new StackPanel { Children = { box } } });
        entries.Fill(Of(Names));
        entries.Select(0);
        Interface.Focus(box);
        Interface.Press(view, PhysicalKey.F4);
        Interface.Press(view, PhysicalKey.ArrowDown);
        entries.Fill(isOffered ? Of("0", "a", "c") : Of("0", "a", "b"));
        await Assert.That(box.IsDropDownOpen).IsTrue();
        await Assert.That(fills).IsEqualTo(1);
        Interface.Press(view, PhysicalKey.ArrowDown);
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => fills == 1 + 1);
        await Assert.That(box.IsDropDownOpen).IsFalse();
        await Assert.That(choices).IsEqualTo(1);
        await Assert.That(entries.Entries.Count).IsEqualTo(Names.Length - 1);
        await Assert.That(entries.Chosen?.Name).IsEqualTo(isOffered ? "c" : null);
        await Assert.That(entries.IsLost).IsEqualTo(!isOffered);
        await Assert.That(FocusFinder.IsWithin(box)).IsTrue();
    });

    /// <summary>After a dialog that was opened from a list, the keyboard is at the entry that is chosen, or at the place of the one that is gone, although its row shows another entry now.</summary>
    /// <param name="after">Entries after the dialog.</param>
    /// <param name="expected">Entry with the keyboard.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("x,d,y,z", "d")]
    [Arguments("z,y,x", "x")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DialogReturnsToItsEntry(string after, string expected) => Interface.RunAsync(async view =>
    {
        var list = new ListBox();
        var entries = EntryList<Entry>.Create(list, static entry => entry.Name, static () => { });
        _ = view.Shell.Pages.Open("page", () => new FakePage("page") { Content = list });
        entries.Fill(Of(Names));
        list.SelectedIndex = Names.Length - 1;
        list.UpdateLayout();
        Interface.Focus(list.ContainerFromIndex(Names.Length - 1)!);
        var answer = view.Shell.Dialogs.ConfirmAsync("Delete it?", "It is gone afterwards.", "Delete");
        entries.Fill(Of(after.Split(',')));
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Interface.Press(view, PhysicalKey.Escape);
        _ = await answer;
        await Assert.That((list.ItemFromContainer(Interface.Focused(view)!) as Entry)?.Name).IsEqualTo(expected);
        await Assert.That(entries.Chosen?.Name).IsEqualTo(expected == Names[^1] ? expected : null);
    });

    /// <summary>The rows stay while the mouse button is held down on one of them, so that the click reaches the button that was pressed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task HeldRowWaits() => Interface.RunAsync(static async view =>
    {
        var clicked = new List<string>();
        var list = new ListBox { ItemTemplate = new FuncDataTemplate<Entry>((entry, _) => entry is null ? new Panel() : Undo(entry)) };
        var entries = EntryList<Entry>.Create(list, static entry => entry.Name, static () => { });
        _ = view.Shell.Pages.Open("page", () => new FakePage("page") { Content = list });
        entries.Fill(Of(Names));
        var button = Interface.Find<Button>(list, static button => Interface.NameOf(button) == "Undo b");
        var window = TopLevel.GetTopLevel(view)!;
        var point = button.TranslatePoint(new Rect(button.Bounds.Size).Center, window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        entries.Fill(Of("0", "a", "b", "c", "d"));
        await Assert.That(entries.Entries.Count).IsEqualTo(Names.Length);
        window.MouseUp(point, MouseButton.Left);
        await Interface.UntilAsync(() => entries.Entries.Count > Names.Length);
        await Assert.That(string.Join(' ', clicked)).IsEqualTo("b");

        Button Undo(Entry entry)
        {
            var undo = new Button { Content = $"Undo {entry.Name}" };
            undo.Click += (_, _) => clicked.Add(entry.Name);
            return undo;
        }
    });

    /// <summary>Of several entries with the same key or without one, the chosen one stays chosen and keeps the keyboard.</summary>
    /// <param name="key">Key of the first two entries.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a")]
    [Arguments(null)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EqualKeysStayApart(string? key) => Interface.RunAsync(async view =>
    {
        var list = new ListBox();
        var entries = EntryList<Entry>.Create(list, entry => entry.Name == "a" ? key : entry.Name, static () => { });
        _ = view.Shell.Pages.Open("page", () => new FakePage("page") { Content = list });
        entries.Fill([new("a", First), new("a", Second), new("b", "old")]);
        list.UpdateLayout();
        Interface.Click(list.ContainerFromIndex(1)!);
        entries.Fill([new("0", string.Empty), new("a", First), new("a", Second), new("b", "new")]);
        await Assert.That(entries.Chosen).IsEqualTo(new("a", Second));
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(list.ContainerFromIndex(1 + 1));
    });

    /// <summary>A list that becomes empty under the user keeps the keyboard, and the same entry has it again when the entries return.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EmptyListKeepsTheKeyboard() => Interface.RunAsync(static async view =>
    {
        var (list, other) = (new ListBox(), new Button { Content = "Other" });
        var entries = EntryList<Entry>.Create(list, static entry => entry.Name, static () => { });
        _ = view.Shell.Pages.Open("page", () => new FakePage("page") { Content = new StackPanel { Children = { other, list } } });
        entries.Fill(Of(Names));
        list.UpdateLayout();
        Interface.Click(list.ContainerFromIndex(1)!);
        entries.Fill([]);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(list);
        entries.Fill(Of("0", "a", "b"));
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(list.ContainerFromIndex(1 + 1));
        await Assert.That(list.Focusable).IsFalse();

        // The user can leave the empty list.
        entries.Fill([]);
        Interface.Focus(other);
        entries.Fill(Of(Names));
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(other);
        await Assert.That(list.Focusable).IsFalse();
    });

    /// <summary>A heading does not take the keyboard when the last entry below it has gone.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task HeadingsTakeNoKeyboard() => Interface.RunAsync(static async view =>
    {
        var list = new ListBox();
        var entries = EntryList<Entry>.Create(list, static entry => entry.Text.Length == 0 ? null : entry.Name, static () => { });
        list.ContainerPrepared += (_, e) => e.Container.IsEnabled = entries.Entries[e.Index].Text.Length != 0;
        _ = view.Shell.Pages.Open("page", () => new FakePage("page") { Content = list });
        entries.Fill([new("Tables", string.Empty), new("a", "table"), new(Heading, string.Empty), new("b", "view"), new("c", "view")]);
        list.UpdateLayout();
        Interface.Click(list.ContainerFromIndex(1)!);
        entries.Fill([new(Heading, string.Empty), new("b", "view"), new("c", "view")]);
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(list.ContainerFromIndex(1));
        await Assert.That(entries.IsLost).IsTrue();
        Interface.Click(list.ContainerFromIndex(1 + 1)!);
        entries.Fill([new(Heading, string.Empty), new("b", "view"), new("Functions", string.Empty)]);
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(list.ContainerFromIndex(1));
    });

    /// <summary>The handler of a choice can fill the list again or choose another entry.</summary>
    /// <param name="fills">Whether it fills the list.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ChoiceCanChangeTheList(bool fills) => Interface.RunAsync(async view =>
    {
        var (list, choices) = (new ListBox(), 0);
        List<Action> reactions = [];
        var entries = EntryList<Entry>.Create(list, static entry => entry.Name, () =>
        {
            choices++;
            reactions[choices - 1]();
        });
        reactions.AddRange(fills ? [Refill, Refill] : [() => entries.Select(Names.Length - 1)]);
        _ = view.Shell.Pages.Open("page", () => new FakePage("page") { Content = list });
        entries.Fill(Of(Names));
        list.UpdateLayout();
        Interface.Focus(list.ContainerFromIndex(0)!);
        Interface.Press(view, PhysicalKey.ArrowDown);
        await Assert.That(choices).IsEqualTo(1);
        await Assert.That(entries.Chosen).IsEqualTo(fills ? new("b", "1") : new("d", string.Empty));
        if (!fills)
        {
            return;
        }

        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(list.ContainerFromIndex(1 + 1));
        Interface.Press(view, PhysicalKey.ArrowDown);
        await Assert.That(entries.Chosen).IsEqualTo(new("c", "2"));

        void Refill() => entries.Fill([new("0", $"{choices}"), new("a", $"{choices}"), new("b", $"{choices}"), new("c", $"{choices}")]);
    });

    /// <summary>A list whose start the user reads does not jump to the chosen entry, and the page around the list does not scroll to it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ReadPlaceStays() => Interface.RunAsync(static async view =>
    {
        var list = new ListBox { Height = Chosen };
        var entries = EntryList<Entry>.Create(list, static entry => entry.Name, static () => { });
        var outer = new ScrollViewer { Content = new StackPanel { Children = { new Border { Height = Chosen * Shown }, list } } };
        _ = view.Shell.Pages.Open("page", () => new FakePage("page") { Content = outer });
        entries.Fill(Numbers(0, "old"));
        entries.Select(Chosen);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var scroll = Interface.Find<ScrollViewer>(list);
        (scroll.Offset, outer.Offset) = (default, default);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        entries.Fill([new(First, "new"), .. Numbers(0, "old")]);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        await Assert.That(entries.Chosen!.Name).IsEqualTo($"{Chosen}");
        await Assert.That(scroll.Offset.Y).IsEqualTo(0);
        await Assert.That(outer.Offset.Y).IsEqualTo(0);
    });

    /// <summary>What the user chooses between two reads that wait stays chosen, and only the latest read is shown.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ChoiceBetweenReadsStays() => Interface.RunAsync(static async view =>
    {
        var (list, choices, fills) = (new ListBox(), 0, 0);
        var entries = EntryList<Entry>.Create(list, static entry => entry.Name, () => choices++, () => fills++);
        _ = view.Shell.Pages.Open("page", () => new FakePage("page") { Content = list });
        entries.Fill(Of(Names));
        entries.Select(0);
        list.UpdateLayout();
        var (row, window) = (list.ContainerFromIndex(1)!, TopLevel.GetTopLevel(view)!);
        var point = row.TranslatePoint(new Rect(row.Bounds.Size).Center, window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        entries.Fill(Of("0", "a"));
        entries.Fill([new("0", "new"), new("a", "new"), new("b", "new")]);
        await Assert.That(fills).IsEqualTo(1);
        window.MouseUp(point, MouseButton.Left);
        await Interface.UntilAsync(() => fills > 1);
        await Assert.That(fills).IsEqualTo(1 + 1);
        await Assert.That(entries.Chosen).IsEqualTo(new("b", "new"));
        await Assert.That(choices).IsEqualTo(1);
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(list.ContainerFromIndex(1 + 1));
    });

    /// <summary>Entries that an open drop-down has asked for replace the others at once, but not while one of them is held down.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PressedEntryOfAnOpenListIsChosen() => Interface.RunAsync(static async view =>
    {
        var box = new ComboBox { Width = Chosen };
        var entries = EntryList<Entry>.Create(box, static entry => entry.Name, static () => { });
        _ = view.Shell.Pages.Open("page", () => new FakePage("page") { Content = new StackPanel { Children = { box } } });
        entries.Fill(Of(Names));
        Interface.Focus(box);
        Interface.Press(view, PhysicalKey.F4);
        entries.Fill(Of("a", "b", "c"), true);
        await Assert.That(entries.Entries.Count).IsEqualTo(Names.Length - 1);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var row = box.ContainerFromIndex(1)!;
        var window = TopLevel.GetTopLevel(row)!;
        var point = row.TranslatePoint(new Rect(row.Bounds.Size).Center, window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        entries.Fill(Of("0", "a", "b", "c"), true);
        window.MouseUp(point, MouseButton.Left);
        await Interface.UntilAsync(() => entries.Entries.Count == Names.Length);
        await Assert.That(entries.Chosen?.Name).IsEqualTo("b");
    });

    /// <summary>Creates numbered entries.</summary>
    /// <param name="first">First number.</param>
    /// <param name="text">Text of all entries.</param>
    /// <returns>The entries.</returns>
    private static Entry[] Numbers(int first, string text)
    {
        var entries = new Entry[Many - first];
        for (var index = 0; index < entries.Length; index++)
        {
            entries[index] = new($"{first + index}", text);
        }

        return entries;
    }

    /// <summary>Creates entries with names.</summary>
    /// <param name="names">Names.</param>
    /// <returns>The entries.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Entry[] Of(params string[] names) => Array.ConvertAll(names, static name => new Entry(name, string.Empty));

    /// <summary>Measures where a row is.</summary>
    /// <param name="list">List.</param>
    /// <param name="index">Position of the entry.</param>
    /// <returns>Distance from the upper edge of the list.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static double Place(ListBox list, int index) => list.ContainerFromIndex(index)!.TranslatePoint(default, list)!.Value.Y;

    /// <summary>Entry of a list.</summary>
    /// <param name="Name">Key.</param>
    /// <param name="Text">What can change.</param>
    private sealed record Entry(string Name, string Text);
}
