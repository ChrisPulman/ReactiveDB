// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Shell;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Checks that dialogs which come late take no key that was meant for something else, and that all others take the keyboard at once.</summary>
public sealed class LateDialogTests
{
    /// <summary>Name of the page and its text field.</summary>
    private const string Page = "page";

    /// <summary>Title and action of the form.</summary>
    private const string Rename = "Rename";

    /// <summary>Field of the form, and its first text.</summary>
    private const string Before = "orders";

    /// <summary>Name that is typed.</summary>
    private const string Sales = "sales";

    /// <summary>Title of a question.</summary>
    private const string Question = "Continue?";

    /// <summary>Repeated key messages while a key is held down.</summary>
    private const int Repeats = 5;

    /// <summary>Notes of two commands, each with one that is posted.</summary>
    private const int Notes = 4;

    /// <summary>A form that opens while the user types takes no letter and no Enter, and works like any other form as soon as the user goes into it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LateFormTakesNoKeys() => Interface.RunAsync(static async view =>
    {
        var dialogs = view.Shell.Dialogs;
        var (page, answer) = (await OpenPageAsync(view), string.Empty);
        var held = HeldCommand.Press(view, async () => answer = await AskNameAsync(view.Shell));
        held.ReleaseAfter("SEL");
        await Interface.UntilAsync(() => dialogs.IsOpen);
        Interface.Type(view, "ECT");
        Interface.Press(view, PhysicalKey.Enter);
        var name = Interface.Find<TextBox>(dialogs);
        await Assert.That(name.Text).IsEqualTo(Before);
        await Assert.That(dialogs.IsOpen).IsTrue();
        await Assert.That(((TextBox)page.View).Text).IsEqualTo("SEL");
        Interface.Press(view, PhysicalKey.Tab);
        Interface.Type(view, Sales);
        Interface.Press(view, PhysicalKey.Enter);
        await held.Completion;
        await Assert.That(answer).IsEqualTo(Sales);
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(page.View);
    });

    /// <summary>A form that the user waits for takes the keyboard, also when the key of its command was held down for a while.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ExpectedFormTakesTheKeyboard() => Interface.RunAsync(static async view =>
    {
        _ = await OpenPageAsync(view);
        var answer = string.Empty;
        var held = HeldCommand.Press(view, async () => answer = await AskNameAsync(view.Shell), Repeats);
        held.Release();
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        Interface.Type(view, Sales);
        Interface.Press(view, PhysicalKey.Enter);
        await held.Completion;
        await Assert.That(answer).IsEqualTo(Sales);
    });

    /// <summary>A key that is held down belongs to the command that it has started, and the next press of the same key does not.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task HeldKeyIsOneStep() => Interface.RunAsync(static async view =>
    {
        _ = await OpenPageAsync(view);
        var (steps, window) = (view.Shell.Steps, TopLevel.GetTopLevel(view)!);
        window.KeyPressQwerty(HeldCommand.Shortcut, RawInputModifiers.None);
        var first = steps.Now;
        for (var index = 0; index < Repeats; index++)
        {
            window.KeyPressQwerty(HeldCommand.Shortcut, RawInputModifiers.None);
        }

        window.KeyReleaseQwerty(HeldCommand.Shortcut, RawInputModifiers.None);
        await Assert.That(steps.Now).IsEqualTo(first);
        window.KeyPressQwerty(HeldCommand.Shortcut, RawInputModifiers.None);
        await Assert.That(steps.IsAfter(first)).IsTrue();
        window.KeyReleaseQwerty(HeldCommand.Shortcut, RawInputModifiers.None);
    });

    /// <summary>The answer to a late question and a chosen file are steps of the same work, so that its next dialog takes the keyboard.</summary>
    /// <param name="choosesFile">Whether the user chooses a file instead of answering a question.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task AnswerContinuesTheWork(bool choosesFile) => Interface.RunAsync(async view =>
    {
        var (shell, answer) = (view.Shell, string.Empty);
        _ = await OpenPageAsync(view);
        shell.Files.Chooser = static _ => Task.FromResult<string?>("orders.csv");
        var held = HeldCommand.Press(view, async () =>
        {
            _ = choosesFile ? await shell.Files.OpenAsync(Question, false) is not null : await shell.Dialogs.ConfirmAsync(Question, "The next step asks for a name.", "Yes");
            answer = await AskNameAsync(shell);
        });
        held.ReleaseAfter("SEL");
        if (!choosesFile)
        {
            await Interface.UntilAsync(() => shell.Dialogs.IsOpen);
            Interface.Click(shell.Dialogs, "Yes");
        }

        await Interface.UntilAsync(() => Interface.Focused(view) is TextBox { Text: Before });
        Interface.Type(view, Sales);
        Interface.Press(view, PhysicalKey.Enter);
        await held.Completion;
        await Assert.That(answer).IsEqualTo(Sales);
    });

    /// <summary>A list of choices that comes late takes no letters. Esc closes it only when it is pressed again, and Tab leads into it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LateChoicesTakeNoKeys() => Interface.RunAsync(static async view =>
    {
        var dialogs = view.Shell.Dialogs;
        _ = await OpenPageAsync(view);
        PaletteEntry? chosen = null;
        PaletteEntry[] entries = [new(Sales, string.Empty, Icons.Database, static () => Task.CompletedTask), new("stores", string.Empty, Icons.Database, static () => Task.CompletedTask)];
        var held = HeldCommand.Press(view, async () => chosen = await CommandPalette.ChooseAsync(view.Shell, "Choose a database", entries));
        held.ReleaseAfter("SEL");
        await Interface.UntilAsync(() => dialogs.IsOpen);
        Interface.Type(view, "ECT");
        Interface.Press(view, PhysicalKey.Enter);
        Interface.Press(view, PhysicalKey.Escape);
        await Assert.That(dialogs.IsOpen).IsTrue();
        await Assert.That(Interface.Find<TextBlock>(dialogs, static text => text.Text is "Press Esc again to close this.").IsEffectivelyVisible).IsTrue();
        Interface.Press(view, PhysicalKey.Tab);
        await Assert.That(((TextBox)Interface.Focused(view)!).Text ?? string.Empty).IsEmpty();
        Interface.Type(view, "store");
        Interface.Press(view, PhysicalKey.Enter);
        await held.Completion;
        await Assert.That(chosen?.Title).IsEqualTo("stores");
    });

    /// <summary>A second question of the same work does not take the keyboard while the first one is open.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SecondQuestionLeavesTheFirstOne() => Interface.RunAsync(static async view =>
    {
        var dialogs = view.Shell.Dialogs;
        var (first, second) = (Task.CompletedTask, Task.FromResult(false));
        var held = HeldCommand.Press(view, async () =>
        {
            first = dialogs.MessageAsync("First", "One table was left out.");
            second = dialogs.ConfirmAsync(Question, "The table exists already.", "Replace");
            await first;
        });
        held.Release();
        await Interface.UntilAsync(() => dialogs.Children.Count > 1);
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That(second.IsCompleted).IsFalse();
        Interface.Click(dialogs.Children[^1], "Cancel");
        await Assert.That(await second).IsFalse();
        Interface.Press(view, PhysicalKey.Enter);
        await held.Completion;
        await Assert.That(dialogs.IsOpen).IsFalse();
    });

    /// <summary>A question of a check that nobody has started takes no key, although the user has done nothing since then.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task QuestionOfNobodyTakesNoKeys() => Interface.RunAsync(static async view =>
    {
        var (shell, page) = (view.Shell, await OpenPageAsync(view));
        var answer = AskAsync();
        Interface.Press(view, PhysicalKey.Enter);
        await Assert.That(answer.IsCompleted).IsFalse();
        Interface.Click(shell.Dialogs, "Cancel");
        await Assert.That(await answer).IsFalse();
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(page.View);

        async Task<bool> AskAsync()
        {
            shell.Steps.BeginAlone();
            await Task.Yield();
            return await shell.Dialogs.ConfirmAsync(Question, "The file is large.", "Yes");
        }
    });

    /// <summary>What a key has started belongs to it, also when it is posted. The next command and everything that runs later on the same thread do not.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task KeysDoNotShareTheirWork() => Interface.RunAsync(static async view =>
    {
        var steps = view.Shell.Steps;
        var courses = new List<object?>();
        view.Shell.Commands.Register(new AppCommand("note", "Note", CommandGroup.Help, _ => Note()) { Gesture = new(Key.F9), IsGlobal = true });
        Interface.Press(view, HeldCommand.Shortcut);
        await Assert.That(steps.Course).IsNull();
        Interface.Press(view, HeldCommand.Shortcut);
        await Assert.That(steps.Course).IsNull();
        await Assert.That(courses.Count).IsEqualTo(Notes);
        await Assert.That(courses[0]).IsNotNull();
        await Assert.That(courses[1]).IsSameReferenceAs(courses[0]);
        await Assert.That(courses[2]).IsNotNull();
        await Assert.That(courses[2]).IsNotSameReferenceAs(courses[0]);
        await Assert.That(courses[^1]).IsSameReferenceAs(courses[2]);

        void Note()
        {
            courses.Add(steps.Course);
            Dispatcher.UIThread.Post(
                static state =>
                {
                    var (list, latest) = ((List<object?>, UserSteps))state!;
                    list.Add(latest.Course);
                },
                (courses, steps),
                DispatcherPriority.Background);
        }
    });

    /// <summary>Opens a page with a text field that has the keyboard.</summary>
    /// <param name="view">Main view.</param>
    /// <returns>The page.</returns>
    private static async Task<FakePage> OpenPageAsync(MainView view)
    {
        var page = view.Shell.Pages.Open(Page, static () => new FakePage(Page));
        await Interface.UntilAsync(() => FocusFinder.IsWithin(page.View));
        return page;
    }

    /// <summary>Asks for a name, whose present value is selected.</summary>
    /// <param name="shell">Application.</param>
    /// <returns>The name, or an empty text.</returns>
    private static async Task<string> AskNameAsync(AppShell shell) =>
        await FormDialog.ShowAsync(shell, new(Rename, Rename, [FormField.Text("name", "Name", Before)])) is { } values ? values.Text("name") : string.Empty;
}
