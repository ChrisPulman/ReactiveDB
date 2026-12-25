// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Text;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.State.Code;

namespace ReactiveDB.UI.Tests.Views.Code;

/// <summary>Checks the SQL editor through real keys and the mouse.</summary>
public sealed class CodeEditorTests
{
    /// <summary>Size of a large script.</summary>
    private const int LargeLength = 5_000_000;

    /// <summary>Places that are replaced one after the other.</summary>
    private const int Places = 200;

    /// <summary>Clicks that select a word.</summary>
    private const int Double = 2;

    /// <summary>Clicks that select a line.</summary>
    private const int Triple = 3;

    /// <summary>Letters typed into a large script.</summary>
    private const string Letters = "'a /* b";

    /// <summary>Longest average time for a letter in a large script with its picture.</summary>
    private static readonly TimeSpan LargestDelay = TimeSpan.FromMilliseconds(250);

    /// <summary>Keys change the text like in other editors.</summary>
    /// <param name="keys">Keys and modifiers separated by spaces.</param>
    /// <param name="text">Text with the caret.</param>
    /// <param name="expected">Expected text with the caret.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("Enter", "  a|b", "  a\n  |b")]
    [Arguments("Tab", "a|", "a   |")]
    [Arguments("Shift+Tab", "    a|", "a|")]
    [Arguments("Control+Slash", "a|\nb", "-- a|\nb")]
    [Arguments("Control+D", "ab|\nc", "ab\nab|\nc")]
    [Arguments("Alt+ArrowDown", "a|\nb", "b\na|")]
    [Arguments("Alt+ArrowUp", "a\nb|", "b|\na")]
    [Arguments("Control+Shift+K", "a|\nb", "b|")]
    [Arguments("Control+ArrowRight", "|one two", "one |two")]
    [Arguments("Control+ArrowLeft", "one two|", "one |two")]
    [Arguments("Control+Backspace", "one two|", "one |")]
    [Arguments("Control+Delete", "|one two", "|two")]
    [Arguments("Home", "  ab|", "  |ab")]
    [Arguments("Home Home", "  ab|", "|  ab")]
    [Arguments("End", "a|b\nc", "ab|\nc")]
    [Arguments("Control+End", "|a\nb", "a\nb|")]
    [Arguments("ArrowDown ArrowDown ArrowUp", "abc|\na\nabc", "abc\na|\nabc")]
    [Arguments("ArrowDown ArrowDown", "abc|\na\nabc", "abc\na\nabc|")]
    [Arguments("Backspace Control+Z", "ab|c", "ab|c")]
    [Arguments("Backspace Control+Z Control+Y", "ab|c", "a|c")]
    [Arguments("Shift+ArrowLeft Delete", "ab|c", "a|c")]
    [Arguments("Control+A Backspace", "ab|c", "|")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task KeysChangeText(string keys, string text, string expected) => CodeWindow.RunAsync(CodeSyntax.Native, text, async window =>
    {
        foreach (var gesture in keys.Split(' '))
        {
            var parts = gesture.Split('+');
            var modifiers = RawInputModifiers.None;
            foreach (var modifier in parts[..^1])
            {
                modifiers |= Enum.Parse<RawInputModifiers>(modifier);
            }

            window.Press(Enum.Parse<PhysicalKey>(parts[^1]), modifiers);
        }

        await Assert.That(window.Text.Insert(window.Caret, "|")).IsEqualTo(expected);
    });

    /// <summary>The clipboard keeps text, and copying without a selection takes the line.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task UsesClipboard() => CodeWindow.RunAsync(CodeSyntax.Native, "one|\ntwo", static async window =>
    {
        window.Press(PhysicalKey.X, RawInputModifiers.Control);
        await Interface.UntilAsync(() => window.Text == "two");
        window.Press(PhysicalKey.Home);
        window.Press(PhysicalKey.V, RawInputModifiers.Control);
        await Interface.UntilAsync(() => window.Text == "one\ntwo");
        window.Press(PhysicalKey.A, RawInputModifiers.Control);
        window.Press(PhysicalKey.C, RawInputModifiers.Control);
        window.Press(PhysicalKey.End, RawInputModifiers.Control);
        window.Press(PhysicalKey.V, RawInputModifiers.Control);
        await Interface.UntilAsync(() => window.Text == "one\ntwoone\ntwo");
    });

    /// <summary>Cutting removes the selected word at once, and a letter that is typed before the clipboard has answered stays.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CutKeepsLaterLetters() => CodeWindow.RunAsync(CodeSyntax.Native, "one two", static async window =>
    {
        var copying = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Editor.Buffer.Selection = new(default, new(0, "one".Length));
        var cutting = window.Editor.CutAsync(copying.Task);
        window.Type("x");
        copying.SetResult();
        await cutting;
        await Assert.That(window.Text).IsEqualTo("x two");
    });

    /// <summary>Pasting replaces the text that was selected when the key was pressed, and follows letters that were typed before the clipboard has answered.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PasteRemembersItsPlace() => CodeWindow.RunAsync(CodeSyntax.Native, "one two", static async window =>
    {
        var reading = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Editor.Buffer.Selection = new(default, new(0, "one".Length));
        var pasting = window.Editor.PasteAsync(reading.Task);
        window.Press(PhysicalKey.End);
        reading.SetResult("four");
        await pasting;
        await Assert.That(window.Text).IsEqualTo("four two");

        reading = new(TaskCreationOptions.RunContinuationsAsynchronously);
        pasting = window.Editor.PasteAsync(reading.Task);
        window.Type("x");
        window.Press(PhysicalKey.ArrowLeft, RawInputModifiers.Shift);
        reading.SetResult("y");
        await pasting;
        await Assert.That(window.Text).IsEqualTo("fouryx two");
    });

    /// <summary>The mouse selects characters, words and lines, and the wheel changes the text size.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task UsesMouse() => CodeWindow.RunAsync(CodeSyntax.Native, "SELECT name\nFROM users", static async window =>
    {
        var name = window.Text.IndexOf("name", StringComparison.Ordinal);
        window.Drag(name, name + "na".Length);
        await Assert.That(window.Editor.Buffer.Selected).IsEqualTo("na");
        window.Click(name + 1, Double);
        await Assert.That(window.Editor.Buffer.Selected).IsEqualTo("name");
        window.Click(0, 1);
        window.Click(name + 1, Triple);
        await Assert.That(window.Editor.Buffer.Selected).IsEqualTo("SELECT name\n");
        var size = window.Settings.EditorTextSize;
        window.Turn(1, RawInputModifiers.Control);
        await Assert.That(window.Settings.EditorTextSize).IsEqualTo(size + 1);
        window.Press(PhysicalKey.Minus, RawInputModifiers.Control);
        await Assert.That(window.Settings.EditorTextSize).IsEqualTo(size);
        window.Press(PhysicalKey.Equal, RawInputModifiers.Control | RawInputModifiers.Shift);
        await Assert.That(window.Settings.EditorTextSize).IsEqualTo(size + 1);
    });

    /// <summary>The menu offers the work with lines to users who do not know the shortcuts.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MenuChangesLines() => CodeWindow.RunAsync(CodeSyntax.Native, "one\ntw|o", static async window =>
    {
        Run("Move up");
        await Assert.That(window.Text).IsEqualTo("two\none");
        Run("Duplicate");
        await Assert.That(window.Text).IsEqualTo("two\ntwo\none");
        Run("Move down");
        await Assert.That(window.Text).IsEqualTo("two\none\ntwo");
        Run("Delete");
        await Assert.That(window.Text).IsEqualTo("two\none");

        void Run(string name)
        {
            foreach (var item in window.Editor.Menu!())
            {
                if (item is not MenuItem { Header: "Lines", ItemsSource: IEnumerable<Control> lines })
                {
                    continue;
                }

                foreach (var line in lines)
                {
                    if (line is MenuItem command && command.Header as string == name)
                    {
                        command.RaiseEvent(new(MenuItem.ClickEvent));
                    }
                }
            }
        }
    });

    /// <summary>Text is found, replaced once and everywhere, and one undo returns it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FindsAndReplaces() => CodeWindow.RunAsync(CodeSyntax.Native, "|id, x\nid, y\nid", static async window =>
    {
        window.Press(PhysicalKey.F, RawInputModifiers.Control);
        window.Type("id");
        await FoundAsync(0);
        await Assert.That(window.Editor.Matches.Count).IsEqualTo(Triple);
        window.Press(PhysicalKey.Enter);
        await FoundAsync(1);
        window.Press(PhysicalKey.F3);
        await FoundAsync(1 + 1);
        window.Press(PhysicalKey.F3, RawInputModifiers.Shift);
        await FoundAsync(1);
        window.Press(PhysicalKey.H, RawInputModifiers.Control);
        window.Press(PhysicalKey.Tab);
        window.Type("key");
        Interface.Click(window.Panel, "Replace all");
        await Interface.UntilAsync(() => window.Text == "key, x\nkey, y\nkey");
        window.Press(PhysicalKey.Escape);
        await Assert.That(window.Editor.IsFocused).IsTrue();
        window.Press(PhysicalKey.Z, RawInputModifiers.Control);
        await Assert.That(window.Text).IsEqualTo("id, x\nid, y\nid");
        window.Press(PhysicalKey.G, RawInputModifiers.Control);
        Interface.Find<TextBox>(window.Panel, static box => box.PlaceholderText == "Line" && box.IsEffectivelyVisible).Text = "2";
        window.Press(PhysicalKey.Enter);
        await Assert.That(window.Editor.Buffer.Caret).IsEqualTo(new(1, 0));

        Task FoundAsync(int line) => Interface.UntilAsync(() => window.Editor.Buffer.Selected == "id" && window.Editor.Buffer.Selection.Start.Line == line);
    });

    /// <summary>Every press of the button replaces one place, also when it comes before the next place is found.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ReplacesOncePerPress() => CodeWindow.RunAsync(CodeSyntax.Native, $"|{string.Concat(Enumerable.Repeat("id\n", Places))}", static async window =>
    {
        var button = await FindAsync(window, "Replace");
        var presses = 0;
        do
        {
            // A quick worker finds the next place before the click returns. Then only a later press comes during a search.
            button.RaiseEvent(new(Button.ClickEvent));
            presses++;
        }
        while (window.Editor.Buffer.Selected.Length != 0);

        button.RaiseEvent(new(Button.ClickEvent));
        presses++;
        await Interface.UntilAsync(() => window.Text.Split("key").Length - 1 == presses);
    });

    /// <summary>Text that is typed while every place is replaced belongs to the text that is searched.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ReplacesInTypedText() => CodeWindow.RunAsync(CodeSyntax.Native, "|id, x\nid, y\nid", static async window =>
    {
        var button = await FindAsync(window, "Replace all");
        var buffer = window.Editor.Buffer;
        var text = window.Text;
        do
        {
            // A quick worker can be ready before the click returns. Then nothing could be typed during its work, and the text starts again.
            buffer.Load(text);
            button.RaiseEvent(new(Button.ClickEvent));
        }
        while (window.Text != text);

        buffer.Selection = new(buffer.Text.End);
        buffer.Insert(", id");
        await Interface.UntilAsync(() => window.Text == "key, x\nkey, y\nkey, key");
    });

    /// <summary>Text that is still composed is shown but does not belong to the script until it is finished.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ComposesText() => CodeWindow.RunAsync(CodeSyntax.Native, "a|b", static async window =>
    {
        var request = new Avalonia.Input.TextInput.TextInputMethodClientRequestedEventArgs { RoutedEvent = InputElement.TextInputMethodClientRequestedEvent };
        window.Editor.RaiseEvent(request);
        await Assert.That(request.Client!.SupportsPreedit).IsTrue();
        request.Client.SetPreeditText("ni");
        using (window.Draw())
        {
            await Assert.That(window.Text).IsEqualTo("ab");
            await Assert.That(window.Editor.Preedit).IsEqualTo("ni");
        }

        request.Client.SetPreeditText(null);
        window.Type("你");
        await Assert.That(window.Text).IsEqualTo("a你b");
    });

    /// <summary>Screen readers can read and replace the text.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task IsAccessible() => CodeWindow.RunAsync(CodeSyntax.Native, "SELECT 1|", static async window =>
    {
        var peer = ControlAutomationPeer.CreatePeerForElement(window.Editor);
        await Assert.That(((IValueProvider)peer).Value).IsEqualTo("SELECT 1");
        ((IValueProvider)peer).SetValue("SELECT 2");
        await Assert.That(window.Text).IsEqualTo("SELECT 2");
        await Assert.That(peer.IsKeyboardFocusable()).IsTrue();
    });

    /// <summary>A script of five megabytes accepts letters at once at its start and its end.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [NotInParallel]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LargeScriptStaysFluid() => CodeWindow.RunAsync(CodeSyntax.Native, Large(), static async window =>
    {
        foreach (var place in (PhysicalKey[])[PhysicalKey.Home, PhysicalKey.End])
        {
            window.Press(place, RawInputModifiers.Control);
            window.Draw()?.Dispose();
            var started = Stopwatch.GetTimestamp();
            foreach (var letter in Letters)
            {
                Interface.Type(window.Panel, letter.ToString());
                window.Draw()?.Dispose();
            }

            var elapsed = Stopwatch.GetElapsedTime(started) / Letters.Length;
            await TestContext.Current!.OutputWriter.WriteLineAsync($"{place}: {elapsed.TotalMilliseconds:N1} ms for a letter");
            await Assert.That(elapsed).IsLessThan(LargestDelay);
        }
    });

    /// <summary>Finds "id" and enters "key" as its replacement.</summary>
    /// <param name="window">Editor.</param>
    /// <param name="action">Text of the button that replaces.</param>
    /// <returns>The button.</returns>
    private static async Task<Button> FindAsync(CodeWindow window, string action)
    {
        window.Press(PhysicalKey.F, RawInputModifiers.Control);
        window.Type("id");
        await Interface.UntilAsync(() => window.Editor.Buffer.Selected == "id");
        window.Press(PhysicalKey.H, RawInputModifiers.Control);
        window.Press(PhysicalKey.Tab);
        window.Type("key");
        return Interface.Find<Button>(window.Panel, button => Interface.NameOf(button) == action);
    }

    /// <summary>Creates a long script.</summary>
    /// <returns>The script.</returns>
    private static string Large()
    {
        var text = new StringBuilder(LargeLength);
        for (var line = 0; text.Length < LargeLength; line++)
        {
            _ = text.Append("INSERT INTO measurements (id, name, value) VALUES (").Append(line).Append(", 'sensor ").Append(line).Append("', ").Append(line).Append(".5);\n");
        }

        return text.ToString();
    }
}
