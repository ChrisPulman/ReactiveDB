// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using ReactiveDB.UI.Tests.Shell;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Checks which keys and clicks are steps of the user, and what belongs to them.</summary>
public sealed class StepWatchTests
{
    /// <summary>Whatever a key starts belongs to it, also when the window starts it after all other handlers.</summary>
    /// <param name="way">How the work is started.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("key")]
    [Arguments("text")]
    [Arguments("posted")]
    [Arguments("default button")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task WorkBelongsToItsKey(string way) => Interface.RunAsync(view =>
    {
        var box = new TextBox();
        var button = new Button { Content = "Apply", IsDefault = way == "default button" };
        return CheckAsync(view, new StackPanel { Children = { box, button } }, Connect, Press);

        void Connect(Action start)
        {
            switch (way)
            {
                case "key":
                {
                    box.KeyDown += (_, _) => start();
                    break;
                }

                case "posted":
                {
                    box.KeyDown += (_, _) => Dispatcher.UIThread.Post(start);
                    break;
                }

                case "text":
                {
                    box.AddHandler(InputElement.TextInputEvent, (_, _) => start(), RoutingStrategies.Tunnel);
                    break;
                }

                default:
                {
                    button.Click += (_, _) => start();
                    break;
                }
            }
        }

        void Press()
        {
            _ = box.Focus();
            Interface.Press(view, PhysicalKey.Enter);
            Interface.Type(view, "x");
        }
    });

    /// <summary>Whatever a click starts belongs to it, also when it is a gesture that is noticed after all other handlers.</summary>
    /// <param name="way">How the work is started.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("press")]
    [Arguments("click")]
    [Arguments("tap")]
    [Arguments("double tap")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task WorkBelongsToItsClick(string way) => Interface.RunAsync(view =>
    {
        var button = new Button { Content = "Apply" };
        return CheckAsync(view, button, Connect, () => Interface.Click(button, count: 1 + 1));

        void Connect(Action start)
        {
            switch (way)
            {
                case "press":
                {
                    button.AddHandler(InputElement.PointerPressedEvent, (_, _) => start(), RoutingStrategies.Tunnel);
                    break;
                }

                case "tap":
                {
                    button.Tapped += (_, _) => start();
                    break;
                }

                case "double tap":
                {
                    button.DoubleTapped += (_, _) => start();
                    break;
                }

                default:
                {
                    button.Click += (_, _) => start();
                    break;
                }
            }
        }
    });

    /// <summary>
    /// Keys that do nothing by themselves, the text of the key of a command and a second start of the same command are not something else that the user does.
    /// The form of the command takes the keyboard.
    /// </summary>
    /// <param name="input">What the user does while the command waits.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("shift")]
    [Arguments("alt")]
    [Arguments("caps lock")]
    [Arguments("louder")]
    [Arguments("text of the key")]
    [Arguments("same command")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task WaitingIsNoStep(string input) => Interface.RunAsync(async view =>
    {
        var (shell, answer) = (view.Shell, string.Empty);
        _ = shell.Pages.Open("page", static () => new FakePage("page"));
        var held = HeldCommand.Create(view, async () => answer = await FakeForm.ShowAsync(shell));
        var window = TopLevel.GetTopLevel(view)!;
        window.KeyPressQwerty(HeldCommand.Shortcut, RawInputModifiers.None);
        if (input == "text of the key")
        {
            window.KeyTextInput(" ");
        }

        window.KeyReleaseQwerty(HeldCommand.Shortcut, RawInputModifiers.None);
        if (input != "text of the key")
        {
            Interface.Press(view, input switch
            {
                "shift" => PhysicalKey.ShiftLeft,
                "alt" => PhysicalKey.AltLeft,
                "caps lock" => PhysicalKey.CapsLock,
                "louder" => PhysicalKey.AudioVolumeUp,
                _ => HeldCommand.Shortcut,
            });
        }

        held.Release();
        await Interface.UntilAsync(() => shell.Dialogs.IsOpen);
        await Assert.That(Interface.Focused(view)).IsSameReferenceAs(Interface.Find<TextBox>(shell.Dialogs));
        Interface.Type(view, "sales");
        Interface.Press(view, PhysicalKey.Enter);
        await held.Completion;
        await Assert.That(answer).IsEqualTo("sales");
    });

    /// <summary>Starts work with a step and checks that it is late after the next step, and that nothing else belongs to the step.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="content">Controls.</param>
    /// <param name="connect">Lets a control start the work.</param>
    /// <param name="step">Key or click.</param>
    /// <returns>Completion of the check.</returns>
    private static async Task CheckAsync(MainView view, Control content, Action<Action> connect, Action step)
    {
        var (steps, isLate, isStarted) = (view.Shell.Steps, (bool?)null, false);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = view.Shell.Pages.Open("page", () => new FakePage("page") { Content = content });
        Dispatcher.UIThread.RunJobs();
        connect(Start);
        step();
        await Assert.That(isStarted).IsTrue();

        // What the program does by itself afterwards belongs to nothing.
        await Assert.That(steps.Course).IsNull();
        Interface.Press(view, PhysicalKey.F8);
        gate.SetResult();
        await Interface.UntilAsync(() => isLate is not null);
        await Assert.That(isLate).IsTrue();

        void Start()
        {
            // The later keys reach the same handler.
            if (isStarted)
            {
                return;
            }

            isStarted = true;
            _ = RunAsync();
        }

        async Task RunAsync()
        {
            await gate.Task;
            isLate = steps.IsLate;
        }
    }
}
