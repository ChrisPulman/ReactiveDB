// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Code;
using ReactiveDB.UI.Tests.Features.Queries;

namespace ReactiveDB.UI.Tests.Views.Code;

/// <summary>Checks help while SQL is written, with real keys and pointer moves.</summary>
public sealed class CodeAssistantTests
{
    /// <summary>Script that creates related tables.</summary>
    private const string Setup = """
        CREATE TABLE customers(id INTEGER PRIMARY KEY, name TEXT);
        CREATE TABLE orders(id INTEGER PRIMARY KEY, customer_id INTEGER REFERENCES customers(id), total DOUBLE)
        """;

    /// <summary>Typing opens proposals, the arrows select, and Tab inserts.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TypingProposes() => RunAsync(static async window =>
    {
        window.Page.Focus();
        Interface.Type(window.View, "select * from cu");
        await Assert.That(window.Query.Assistant.Proposals.IsOpen).IsTrue();
        Interface.Press(window.View, PhysicalKey.Tab);
        await Assert.That(window.Page.Sql).IsEqualTo("select * from customers");
        await Assert.That(window.Query.Assistant.Proposals.IsOpen).IsFalse();
        Interface.Type(window.View, " c join ");
        Interface.Press(window.View, PhysicalKey.Space, RawInputModifiers.Control);
        await Assert.That(window.Query.Assistant.Proposals.Selected!.Kind).IsEqualTo(CompletionKind.Join);
        Interface.Press(window.View, PhysicalKey.ArrowDown);
        Interface.Press(window.View, PhysicalKey.ArrowUp);
        Interface.Press(window.View, PhysicalKey.Enter);
        await Assert.That(window.Page.Sql).IsEqualTo("select * from customers c join orders ON orders.customer_id = c.id");
    });

    /// <summary>The proposals close when the query runs, because they would cover its rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RunningClosesProposals() => RunAsync(static async window =>
    {
        window.Page.Focus();
        Interface.Type(window.View, "select * from cu");
        await Assert.That(window.Query.Assistant.Proposals.IsOpen).IsTrue();
        Interface.Press(window.View, PhysicalKey.F5);
        await Assert.That(window.Query.Assistant.Proposals.IsOpen).IsFalse();
        await Interface.UntilAsync(() => !window.Query.Bar.IsRunning && window.Query.Current is { Phase.Value: RunPhase.Completed or RunPhase.Failed });
        await Assert.That(window.Query.Assistant.Proposals.IsOpen).IsFalse();
    });

    /// <summary>A word that is complete leaves Enter to the editor, and Escape hides the proposals.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CompleteWordsLeaveEnter() => RunAsync(static async window =>
    {
        window.Page.Focus();
        Interface.Type(window.View, "select");
        Interface.Press(window.View, PhysicalKey.Enter);
        Interface.Type(window.View, "na");
        Interface.Press(window.View, PhysicalKey.Escape);
        await Assert.That(window.Query.Assistant.Proposals.IsOpen).IsFalse();
        Interface.Press(window.View, PhysicalKey.Enter);
        await Assert.That(window.Page.Sql).IsEqualTo("select\nna\n");
    });

    /// <summary>Enter after the short name of a table starts a line, and Tab or an arrow key still selects a word.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ShortNamesLeaveEnter() => RunAsync(static async window =>
    {
        window.Page.Focus();
        Interface.Type(window.View, "select * from customers c");
        Interface.Press(window.View, PhysicalKey.Enter);
        Interface.Type(window.View, "join orders o");
        await Assert.That(window.Query.Assistant.Proposals.IsOpen).IsTrue();
        Interface.Press(window.View, PhysicalKey.Enter);
        await Assert.That(window.Page.Sql).IsEqualTo("select * from customers c\njoin orders o\n");
        window.Page.Sql = string.Empty;
        Interface.Type(window.View, "select * from customers wh");
        Interface.Press(window.View, PhysicalKey.Tab);
        await Assert.That(window.Page.Sql).IsEqualTo("select * from customers where");
        window.Page.Sql = string.Empty;
        Interface.Type(window.View, "select * from customers o");
        Interface.Press(window.View, PhysicalKey.ArrowDown);
        Interface.Press(window.View, PhysicalKey.ArrowDown);
        Interface.Press(window.View, PhysicalKey.Enter);
        await Assert.That(window.Page.Sql).IsEqualTo("select * from customers order");
    });

    /// <summary>A name of a new table is offered after the script that created it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NewNamesAppear() => RunAsync(static async window =>
    {
        _ = await window.ExecuteAsync("CREATE TABLE zebras(id INTEGER)");
        window.Page.Sql = string.Empty;
        await SourceNames.Of(window.Page.Session).ReadAsync();
        Interface.Type(window.View, "select * from zeb");
        await Assert.That(window.Query.Assistant.Proposals.Selected?.Insert).IsEqualTo("zebras");
    });

    /// <summary>The selected proposal stays selected when new names of the source arrive, and a closed list stays closed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LateNamesKeepTheChoice() => RunAsync(static async window =>
    {
        var (assistant, names) = (window.Query.Assistant, SourceNames.Of(window.Page.Session));
        window.Page.Focus();
        Interface.Type(window.View, "select * from ");
        _ = await window.Page.Session.ExecuteAsync("CREATE TABLE apples(id INTEGER)", CancellationToken.None);
        names.Refresh();

        // The names nearly always arrive after the key, because both use the thread of the interface.
        var earlier = assistant.Proposals.Proposals;
        var asking = assistant.ProposeAsync();
        _ = assistant.HandleKey(Key.Down, KeyModifiers.None);
        var chosen = assistant.Proposals.Selected!.Text;
        await asking;
        await Assert.That(assistant.Proposals.Proposals).IsNotSameReferenceAs(earlier);
        await Assert.That(assistant.Proposals.Proposals.Items[0].Text).IsEqualTo("apples");
        await Assert.That(assistant.Proposals.Selected!.Text).IsEqualTo(chosen);

        names.Refresh();
        asking = assistant.ProposeAsync();
        await Assert.That(assistant.HandleKey(Key.Escape, KeyModifiers.None)).IsTrue();
        await asking;
        await Assert.That(assistant.Proposals.IsOpen).IsFalse();
    });

    /// <summary>The arguments of a function appear while they are written, with the present one in bold.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ArgumentsAreShown() => RunAsync(static async window =>
    {
        window.Page.Focus();
        Interface.Type(window.View, "select date_trunc(");
        await Assert.That(Bold(window)).IsEqualTo("part");
        Interface.Type(window.View, "'month',");
        await Assert.That(Bold(window)).IsEqualTo(" date");
        Interface.Type(window.View, " now())");
        await Assert.That(Bold(window)).IsNull();
    });

    /// <summary>The pointer explains functions and columns after a short rest.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PointerExplains() => RunAsync(static async window =>
    {
        window.Page.Sql = "SELECT upper(name), id FROM customers";
        await HoverAsync(window, window.Page.Sql.IndexOf("pper", StringComparison.Ordinal), "capital letters");
        await HoverAsync(window, window.Page.Sql.IndexOf("ame", StringComparison.Ordinal), "Column of customers");
        await HoverAsync(window, window.Page.Sql.IndexOf("d FROM", StringComparison.Ordinal), "primary key");
        await HoverAsync(window, window.Page.Sql.IndexOf("ustomers", StringComparison.Ordinal), "Table customers");
    });

    /// <summary>The function reference explains the function at the caret and inserts another one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ReferenceInserts() => RunAsync(static async window =>
    {
        window.Press("SELECT upper|", PhysicalKey.F1, RawInputModifiers.Shift);
        await Interface.UntilAsync(() => window.Shell.Dialogs.IsOpen);
        await Assert.That(window.Shows("capital letters")).IsTrue();
        await Assert.That(LayoutCheck.Problems(window.View)).IsEmpty();
        Interface.Type(window.View, "row_num");
        await Assert.That(window.Shows("Numbers the rows")).IsTrue();
        await window.AnswerAsync("Insert");
        await Assert.That(window.Page.Sql).IsEqualTo("SELECT upperrow_number(");
    });

    /// <summary>Runs a check after the names of the source are known.</summary>
    /// <param name="check">Interface check.</param>
    /// <returns>Completion of the check.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task RunAsync(Func<QueryWindow, Task> check) => QueryWindow.RunAsync(Setup, async window =>
    {
        _ = await SourceNames.Of(window.Page.Session).ReadAsync();
        await check(window);
    });

    /// <summary>Rests the pointer over a letter and waits for an explanation.</summary>
    /// <param name="window">Application.</param>
    /// <param name="offset">Letter.</param>
    /// <param name="text">Expected part of the explanation.</param>
    /// <returns>Completion after the explanation is visible.</returns>
    private static async Task HoverAsync(QueryWindow window, int offset, string text)
    {
        var editor = window.Query.Editor;
        var position = editor.Buffer.Text.Position(offset);
        var point = new Point(editor.Gutter + (editor.Font.Cell * position.Column), editor.Font.LineHeight / (1 + 1));
        var top = TopLevel.GetTopLevel(editor)!;
        top.MouseMove(editor.TranslatePoint(point, top)!.Value);
        await Interface.UntilAsync(() => Texts(window).Exists(shown => shown.Contains(text, StringComparison.Ordinal)));
    }

    /// <summary>Lists every visible text of the window, also in popups.</summary>
    /// <param name="window">Application.</param>
    /// <returns>The texts.</returns>
    private static List<string> Texts(QueryWindow window)
    {
        var texts = new List<string>();
        foreach (var visual in TopLevel.GetTopLevel(window.View)!.GetVisualDescendants())
        {
            if (visual is TextBlock { IsEffectivelyVisible: true, Text: { } text })
            {
                texts.Add(text);
            }
        }

        return texts;
    }

    /// <summary>Finds the argument that stands out.</summary>
    /// <param name="window">Application.</param>
    /// <returns>Its text, or null.</returns>
    private static string? Bold(QueryWindow window)
    {
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        foreach (var visual in TopLevel.GetTopLevel(window.View)!.GetVisualDescendants())
        {
            if (visual is TextBlock { IsEffectivelyVisible: true, Inlines: [_, Run { FontWeight: Avalonia.Media.FontWeight.Bold } run, ..] })
            {
                return run.Text;
            }
        }

        return null;
    }
}
