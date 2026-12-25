// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Data;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Checks that a press on Cancel reaches the script, and that the keyboard of an editor always has a place.</summary>
public sealed class QueryKeyboardTests
{
    /// <summary>Button that stops a script.</summary>
    private const string Cancel = "Cancel";

    /// <summary>Script with one result.</summary>
    private const string Single = "SELECT price FROM items";

    /// <summary>Script with one command.</summary>
    private const string Command = "command";

    /// <summary>Script with two results.</summary>
    private const string Several = "several";

    /// <summary>Column names of the prepared rows.</summary>
    private const string Columns = "id,name";

    /// <summary>Time that a computer under load does not need between two steps of a check.</summary>
    private static readonly TimeSpan Long = TimeSpan.FromHours(1);

    /// <summary>Lists the scripts that hide the rows, and whether they fail.</summary>
    /// <returns>Script, and whether it fails after its result.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static IEnumerable<(string Sql, bool Fails)> Hidden() => [(Command, false), (Single, true), (Command, true)];

    /// <summary>A press on Cancel that began while the script was checked stops the script that has started meanwhile.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HeldCancelStopsTheStartedScript()
    {
        var answers = new HeldAnswers();
        answers.Hold();
        await EditorWindow.RunAsync(answers.Answer, async window =>
        {
            var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            window.Preparing = gate.Task;
            window.Editor.Sql = Single;
            window.Press("Run");
            var held = HeldMouse.Press(Interface.Find<Button>(window.Editor, static button => button.Content is Cancel));
            await Assert.That(window.Editor.Current).IsNull();
            gate.SetResult();
            await Interface.UntilAsync(() => window.Editor.Bar.IsRunning);
            held.Release();
            await Assert.That(window.Editor.Current!.IsCanceling).IsTrue();
            await window.FinishedAsync();
            await Assert.That(window.Editor.Current.Phase.Value).IsEqualTo(RunPhase.Canceled);
        });
    }

    /// <summary>The Enter key that comes too late for Cancel neither replaces the selected text nor starts the script again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LateEnterOnCancelChangesNothing()
    {
        var answers = new HeldAnswers();
        await EditorWindow.RunAsync(answers.Answer, async window =>
        {
            window.Editor.ReactionTime = Long;
            window.Editor.Sql = Single;
            var editor = window.Editor.Editor;
            await Assert.That(editor.Focus()).IsTrue();
            Interface.Press(editor, PhysicalKey.A, RawInputModifiers.Control);
            await Assert.That(editor.Buffer.Selected).IsEqualTo(Single);
            answers.Hold();
            window.Press("Run");
            await Interface.UntilAsync(() => window.Editor.Bar.IsRunning);
            await Assert.That(Interface.Find<Button>(window.Editor, static button => button.Content is Cancel).Focus()).IsTrue();
            answers.Release();
            await window.FinishedAsync();
            Interface.Press(window.Editor, PhysicalKey.Enter);
            await Assert.That(window.Editor.Sql).IsEqualTo(Single);
            await Assert.That(window.Editor.Bar.IsRunning).IsFalse();
            await Assert.That(window.Session.Channels[0].Limits.Count).IsEqualTo(1);

            // The next one is meant for the button that has the keyboard now.
            window.Editor.ReactionTime = TimeSpan.Zero;
            Interface.Press(window.Editor, PhysicalKey.Enter);
            await Interface.UntilAsync(() => window.Session.Channels[0].Limits.Count > 1);
            await window.FinishedAsync();
        });
    }

    /// <summary>A second Enter on a button that cannot be used any more does not replace the selected text, although the editor has the keyboard then.</summary>
    /// <param name="name">Button.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("Run")]
    [Arguments(Cancel)]
    public async Task SecondEnterReplacesNoText(string name)
    {
        var answers = new HeldAnswers();
        answers.Hold();
        await EditorWindow.RunAsync(answers.Answer, async window =>
        {
            window.Editor.ReactionTime = Long;
            window.Editor.Sql = Single;
            var editor = window.Editor.Editor;
            await Assert.That(editor.Focus()).IsTrue();
            Interface.Press(editor, PhysicalKey.A, RawInputModifiers.Control);
            if (name == Cancel)
            {
                window.Press("Run");
                await Interface.UntilAsync(() => window.Editor.Bar.IsRunning);
            }

            await Assert.That(Interface.Find<Button>(window.Editor, button => button.Content as string == name).Focus()).IsTrue();
            Interface.Press(window.Editor, PhysicalKey.Enter);
            await Interface.UntilAsync(() => editor.IsFocused);
            Interface.Press(window.Editor, PhysicalKey.Enter);
            await Assert.That(window.Editor.Sql).IsEqualTo(Single);

            // The next one is meant for the editor.
            window.Editor.ReactionTime = TimeSpan.Zero;
            Interface.Press(window.Editor, PhysicalKey.Enter);
            await Assert.That(window.Editor.Sql).IsNotEqualTo(Single);
            answers.Release();
            await window.FinishedAsync();
        });
    }

    /// <summary>The space bar that is still held on Cancel when the script ends, and repeats itself, does not start the script again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HeldSpaceStartsNothing()
    {
        var answers = new HeldAnswers();
        answers.Hold();
        await EditorWindow.RunAsync(answers.Answer, async window =>
        {
            window.Editor.Sql = Single;
            window.Press("Run");
            await Interface.UntilAsync(() => window.Editor.Bar.IsRunning);
            await Assert.That(Interface.Find<Button>(window.Editor, static button => button.Content is Cancel).Focus()).IsTrue();
            var top = TopLevel.GetTopLevel(window.Editor)!;
            top.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
            answers.Release();
            await window.FinishedAsync();
            await Interface.UntilAsync(() => Interface.Find<Button>(window.Editor, static button => button.Content is "Run").IsFocused);
            window.Editor.ReactionTime = TimeSpan.Zero;
            top.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
            top.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);
            Interface.Draw();
            await Assert.That(window.Editor.Bar.IsRunning).IsFalse();
            await Assert.That(window.Session.Channels[0].Limits.Count).IsEqualTo(1);
        });
    }

    /// <summary>The keyboard goes to the editor when the user has stopped the script with the button.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CanceledScriptReturnsToTheEditor()
    {
        var answers = new HeldAnswers();
        answers.Hold();
        await EditorWindow.RunAsync(answers.Answer, async window =>
        {
            window.Editor.Sql = Single;
            window.Press("Run");
            await Interface.UntilAsync(() => window.Editor.Bar.IsRunning);
            Interface.Click(Interface.Find<Button>(window.Editor, static button => button.Content is Cancel));
            await window.FinishedAsync();
            await Assert.That(window.Editor.Current!.Phase.Value).IsEqualTo(RunPhase.Canceled);
            await Assert.That(window.Editor.Editor.IsFocused).IsTrue();
        });
    }

    /// <summary>The keyboard goes to the editor when the rows that had it are hidden by a message.</summary>
    /// <param name="sql">Next script.</param>
    /// <param name="fails">Whether that one fails.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(nameof(Hidden))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task HiddenRowsPassTheKeyboardOn(string sql, bool fails) => EditorWindow.RunAsync(Answer, async window =>
    {
        await window.ExecuteAsync(Single);
        await Assert.That(window.Editor.Results.Grid.Focus()).IsTrue();
        window.Session.Channels[0].Failure = fails ? new IOException("The connection was lost.") : null;
        window.Editor.Sql = sql;
        window.Press("Run");
        await window.FinishedAsync();
        await Interface.UntilAsync(() => !window.Editor.Results.Grid.IsEffectivelyVisible);
        await Interface.UntilAsync(() => window.Editor.Editor.IsFocused);
    });

    /// <summary>The keyboard goes to the editor when the strip that had it is hidden, because the next script has only one result.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task HiddenStripPassesTheKeyboardOn() => EditorWindow.RunAsync(Answer, static async window =>
    {
        await window.ExecuteAsync(Several);
        await Assert.That(Interface.Find<TabStripItem>(window.Editor, static item => item.Content is "Result 2 (1)").Focus()).IsTrue();
        window.Editor.Sql = Single;
        window.Press("Run");
        await window.FinishedAsync();
        await Interface.UntilAsync(() => window.Results.Length == 0);
        await Interface.UntilAsync(() => window.Editor.Editor.IsFocused);
    });

    /// <summary>Creates the outcomes of a script.</summary>
    /// <param name="sql">Script.</param>
    /// <returns>Outcomes.</returns>
    private static IEnumerable<StatementResult> Answer(string sql) => sql switch
    {
        Command => [new(sql, null, 1)],
        Several => [new("SELECT 1", SessionReader.Rows(Columns, "1|a"), 0), new("SELECT 2", SessionReader.Rows(Columns, "2|b"), 0)],
        _ => [new(sql, SessionReader.Rows(Columns, "1|a"), 0)],
    };
}
