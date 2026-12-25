// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using ReactiveDB.UI.Tests.Shell;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Checks that buttons which are created again stay under the hands of the user.</summary>
public sealed class RebuilderTests
{
    /// <summary>First button.</summary>
    private const string Refresh = "Refresh";

    /// <summary>Second button.</summary>
    private const string BackUp = "Back up";

    /// <summary>Third button.</summary>
    private const string Check = "Check";

    /// <summary>The keyboard goes to the button with the same name, wherever it is now, or to the nearest one.</summary>
    /// <param name="after">Buttons afterwards.</param>
    /// <param name="expected">Button with the keyboard.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("Refresh,Back up,Check", BackUp)]
    [Arguments("Stop,Refresh,Check,Back up", BackUp)]
    [Arguments("Refresh,Check", Check)]
    [Arguments("Refresh", Refresh)]
    [Arguments("", "Elsewhere")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task KeyboardFindsItsButton(string after, string expected) => Interface.RunAsync(async view =>
    {
        var (row, other) = (new StackPanel(), new Button { Content = "Elsewhere" });
        _ = view.Shell.Pages.Open("page", () => new FakePage("page") { Content = new StackPanel { Children = { row, other } } });
        var buttons = Rebuilder.Create(row, () => _ = other.Focus());
        buttons.Run(() => Fill(row, [Refresh, BackUp, Check], static _ => { }));
        await Assert.That(Interface.Focused(view)).IsNull();
        _ = Interface.Find<Button>(row, static button => Interface.NameOf(button) == BackUp).Focus();
        buttons.Run(() => Fill(row, after.Split(',', StringSplitOptions.RemoveEmptyEntries), static _ => { }));
        await Assert.That(Interface.NameOf((Button)Interface.Focused(view)!)).IsEqualTo(expected);
    });

    /// <summary>The user goes on typing in the middle of a text whose input was created again, also when it belongs to a list that can be typed.</summary>
    /// <param name="isList">Whether the input is a list.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TypingGoesOn(bool isList) => Interface.RunAsync(async view =>
    {
        var row = new StackPanel();
        _ = view.Shell.Pages.Open("page", () => new FakePage("page") { Content = row });
        var inputs = Rebuilder.Create(row);
        inputs.Run(() => Show("ban"));
        var before = Interface.Find<TextBox>(row, Belongs);
        _ = before.Focus(NavigationMethod.Tab);
        before.CaretIndex = 1;
        before.ClearSelection();
        Interface.Type(view, "e");
        inputs.Run(() => Show(before.Text!));
        var after = Interface.Find<TextBox>(row, Belongs);
        await Assert.That(after).IsNotSameReferenceAs(before);
        await Assert.That(after.IsFocused).IsTrue();
        Interface.Type(view, "g");
        await Assert.That(after.Text).IsEqualTo("began");

        static bool Belongs(TextBox box) => Avalonia.Automation.AutomationProperties.GetName(box.TemplatedParent as ComboBox ?? (Control)box) == Check;

        void Show(string text)
        {
            // Both inputs in front of it accept the keyboard, so its position alone does not lead back to it.
            Control[] others = row.Children.Count == 0 ? [] : [new Button { Content = Refresh }, new TextBox()];
            Control input = isList ? new ComboBox { IsEditable = true, Text = text } : new TextBox { Text = text };
            Avalonia.Automation.AutomationProperties.SetName(input, Check);
            row.Children.Clear();
            row.Children.AddRange([.. others, input]);
        }
    });

    /// <summary>A button that is held down with the mouse or the space bar stays until it is released, and its action runs. The latest change follows.</summary>
    /// <param name="usesKey">Whether the space bar is held down.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task HeldButtonStays(bool usesKey) => Interface.RunAsync(async view =>
    {
        var (row, outdated) = (new StackPanel(), 0);
        List<string> clicked = [];
        _ = view.Shell.Pages.Open("page", () => new FakePage("page") { Content = row });
        var buttons = Rebuilder.Create(row);
        buttons.Run(() => Fill(row, [Refresh, BackUp], clicked.Add));
        var button = Interface.Find<Button>(row, static button => Interface.NameOf(button) == BackUp);
        _ = button.Focus();
        var window = TopLevel.GetTopLevel(view)!;
        var point = button.TranslatePoint(new Rect(button.Bounds.Size).Center, window)!.Value;
        if (usesKey)
        {
            window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
        }
        else
        {
            window.MouseDown(point, MouseButton.Left);
        }

        buttons.Run(() => outdated++);
        buttons.Run(() => Fill(row, [Check, Refresh, BackUp], clicked.Add));
        await Assert.That(row.Children.Count).IsEqualTo(1 + 1);
        if (usesKey)
        {
            window.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);
        }
        else
        {
            window.MouseUp(point, MouseButton.Left);
        }

        await Interface.UntilAsync(() => row.Children.Count > 1 + 1);
        await Assert.That(string.Join(' ', clicked)).IsEqualTo(BackUp);
        await Assert.That(outdated).IsEqualTo(0);
        await Assert.That(Interface.NameOf((Button)Interface.Focused(view)!)).IsEqualTo(BackUp);
    });

    /// <summary>A button that is removed while it is held down does not stop later changes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RemovedButtonStopsNothing() => Interface.RunAsync(static async view =>
    {
        var row = new StackPanel();
        _ = view.Shell.Pages.Open("page", () => new FakePage("page") { Content = row });
        var buttons = Rebuilder.Create(row);
        buttons.Run(() => Fill(row, [Refresh, BackUp], static _ => { }));
        var button = Interface.Find<Button>(row);
        var window = TopLevel.GetTopLevel(view)!;
        var point = button.TranslatePoint(new Rect(button.Bounds.Size).Center, window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        buttons.Run(() => Fill(row, [Check], static _ => { }));
        row.Children.Clear();
        window.MouseUp(point, MouseButton.Left);
        await Interface.UntilAsync(() => row.Children.Count == 1);
    });

    /// <summary>A press that ends beside the button, or that the system takes away, changes nothing, and the buttons are created again afterwards.</summary>
    /// <param name="isLost">Whether the system takes the mouse away.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PressCanEndElsewhere(bool isLost) => Interface.RunAsync(async view =>
    {
        IPointer? pointer = null;
        var (row, other) = (new StackPanel(), new Button { Content = Refresh });
        List<string> clicked = [];
        _ = view.Shell.Pages.Open("page", () => new FakePage("page") { Content = new StackPanel { Children = { row, other } } });
        var buttons = Rebuilder.Create(row);
        buttons.Run(() => Fill(row, [Refresh, BackUp], clicked.Add));
        var window = TopLevel.GetTopLevel(view)!;
        window.AddHandler(InputElement.PointerPressedEvent, (_, e) => pointer = e.Pointer, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        window.MouseDown(CenterOf(Interface.Find<Button>(row)), MouseButton.Left);
        buttons.Run(() => Fill(row, [Check], clicked.Add));
        window.MouseMove(CenterOf(other));
        await Assert.That(row.Children.Count).IsEqualTo(1 + 1);
        if (isLost)
        {
            pointer!.Capture(null);
        }
        else
        {
            window.MouseUp(CenterOf(other), MouseButton.Left);
        }

        await Interface.UntilAsync(() => row.Children.Count == 1);
        await Assert.That(clicked.Count).IsEqualTo(0);

        static Point CenterOf(Button button) => button.TranslatePoint(new Rect(button.Bounds.Size).Center, TopLevel.GetTopLevel(button)!)!.Value;
    });

    /// <summary>A page that is left while a change waits for the end of a press or for an open list is up to date when the user returns.</summary>
    /// <param name="isOpen">Whether a list is open instead of a button that is held down.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LeftPageIsUpToDate(bool isOpen) => Interface.RunAsync(async view =>
    {
        var (row, changes, pages) = (new StackPanel(), 0, view.Shell.Pages);
        var page = pages.Open("page", () => new FakePage("page") { Content = row });
        var (list, button) = (new ComboBox { ItemsSource = new[] { Refresh } }, new Button { Content = Refresh });
        row.Children.AddRange([list, button]);
        var other = pages.Open("other", static () => new FakePage("other"));
        pages.Activate(page);
        var buttons = Rebuilder.Create(row);
        _ = isOpen ? list.Focus() : button.Focus();
        TopLevel.GetTopLevel(view)!.KeyPressQwerty(isOpen ? PhysicalKey.F4 : PhysicalKey.Space, RawInputModifiers.None);
        buttons.Run(() => changes++);
        await Assert.That(changes).IsEqualTo(0);
        pages.Activate(other);
        await Interface.UntilAsync(() => changes == 1);
        await Assert.That(await pages.CloseAsync(page)).IsTrue();
        buttons.Run(() => changes++);
        await Assert.That(changes).IsEqualTo(1 + 1);
    });

    /// <summary>A change that waited still belongs to the work that has asked for it, and not to the release of the button.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task WaitingChangeKeepsItsCourse() => Interface.RunAsync(static async view =>
    {
        var (row, button, steps) = (new StackPanel(), new Button { Content = Refresh }, view.Shell.Steps);
        row.Children.Add(button);
        _ = view.Shell.Pages.Open("page", () => new FakePage("page") { Content = row });
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var (buttons, isLate) = (Rebuilder.Create(row), (bool?)null);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = button.Focus();
        var reading = ReadAsync();
        TopLevel.GetTopLevel(view)!.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
        gate.SetResult();
        await reading;
        await Assert.That(isLate).IsNull();
        TopLevel.GetTopLevel(view)!.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);
        await Interface.UntilAsync(() => isLate is not null);
        await Assert.That(isLate).IsTrue();

        async Task ReadAsync()
        {
            steps.Begin();
            await gate.Task;
            buttons.Run(() => isLate = steps.IsLate);
        }
    });

    /// <summary>Creates buttons.</summary>
    /// <param name="row">Panel.</param>
    /// <param name="names">Names.</param>
    /// <param name="clicked">Receives the name of a button that was used.</param>
    private static void Fill(StackPanel row, string[] names, Action<string> clicked)
    {
        row.Children.Clear();
        foreach (var name in names)
        {
            var button = new Button { Content = name };
            button.Click += (_, _) => clicked(name);
            row.Children.Add(button);
        }
    }
}
