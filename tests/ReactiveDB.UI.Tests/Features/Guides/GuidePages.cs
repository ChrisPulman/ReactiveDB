// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Features.Guides;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Guides;

namespace ReactiveDB.UI.Tests.Features.Guides;

/// <summary>Uses the pages that work without SQL, with the mouse and the keyboard.</summary>
internal static class GuidePages
{
    /// <summary>Command that lists the tasks.</summary>
    internal const string Tasks = "guided-tasks";

    /// <summary>Opens the sample shop.</summary>
    /// <param name="view">Main view.</param>
    /// <returns>The source.</returns>
    internal static async Task<IDataSession> OpenSampleAsync(MainView view)
    {
        await view.Shell.Commands.RunAsync(CommandIds.Sample);
        await Interface.UntilAsync(() => view.Shell.Sources.Items.Count != 0 && view.Shell.Explorer.Nodes.Count > 1);
        return view.Shell.Sources.Items[0];
    }

    /// <summary>Finds a task by some words and opens it with Enter.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="words">Searched words.</param>
    /// <returns>The page, whose tables are read.</returns>
    internal static async Task<TaskPage> OpenTaskAsync(MainView view, string words)
    {
        await view.Shell.Commands.RunAsync(Tasks);
        Interface.Type(view, words);
        Interface.Press(view, PhysicalKey.Enter);
        var page = (TaskPage)view.Shell.Pages.Current!;
        await page.Ready;
        return page;
    }

    /// <summary>Checks that everything fits and nothing overlaps.</summary>
    /// <param name="root">Part of the window.</param>
    /// <param name="name">Name for a failure.</param>
    /// <returns>Completion of the check.</returns>
    internal static async Task CheckLayoutAsync(Control root, string name)
    {
        root.UpdateLayout();
        await Assert.That(string.Join('\n', LayoutCheck.Problems(root))).IsEmpty().Because(name);
    }

    /// <summary>Waits until an answer belongs to the latest choices.</summary>
    /// <param name="answer">Answer.</param>
    /// <returns>Completion when the rows are visible.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task AnsweredAsync(AnswerView answer) => Interface.UntilAsync(() => answer.IsAnswered || answer.Current is { Phase.Value: RunPhase.Failed });

    /// <summary>Reads an answer.</summary>
    /// <param name="answer">Answer.</param>
    /// <returns>Rows separated by semicolons and values by vertical bars.</returns>
    /// <exception cref="InvalidOperationException">The query failed.</exception>
    internal static async Task<string> ReadAsync(AnswerView answer)
    {
        await AnsweredAsync(answer);
        return answer.Results.Selected?.Rows is { } rows
            ? await SessionReader.TextAsync(rows.ScanAsync(0, rows.Count, CancellationToken.None))
            : throw new InvalidOperationException(answer.Current?.Failure?.Message ?? "There are no rows.");
    }

    /// <summary>Closes the open dialog with Escape.</summary>
    /// <param name="view">Main view.</param>
    /// <returns>Completion when the dialog has closed.</returns>
    internal static async Task EscapeAsync(MainView view)
    {
        Interface.Press(view, PhysicalKey.Escape);
        await Interface.UntilAsync(() => !view.Shell.Dialogs.IsOpen);
    }

    /// <summary>Reports whether a button can be pressed.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="text">Text of the button.</param>
    /// <returns>Whether the user can use it.</returns>
    internal static bool HasButton(MainView view, string text)
    {
        foreach (var visual in view.GetVisualDescendants())
        {
            if (visual is Button { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } button && Equals(button.Content, text))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Finds a visible view beside the grid.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="title">Title of the view.</param>
    /// <returns>The tab, or null while the view is not offered.</returns>
    internal static TabStripItem? Tab(MainView view, string title)
    {
        foreach (var visual in view.GetVisualDescendants())
        {
            if (visual is TabStripItem { IsEffectivelyVisible: true } tab && Equals(tab.Content, title))
            {
                return tab;
            }
        }

        return null;
    }

    /// <summary>Selects a value of a choice with the keyboard, as soon as it is offered for the present values of the other fields.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="field">Name of the input.</param>
    /// <param name="value">Text of the value.</param>
    /// <returns>Completion when the value is selected and no field is read any more.</returns>
    /// <exception cref="InvalidOperationException">The value is not offered.</exception>
    internal static async Task ChooseAsync(MainView view, string field, string value)
    {
        try
        {
            await Interface.UntilAsync(() => Choose(view, field, value));
        }
        catch (OperationCanceledException error)
        {
            throw new InvalidOperationException($"{field} does not offer {value}. {Texts(view.Shell.Dialogs)}", error);
        }
    }

    /// <summary>Replaces the text of an input with the keyboard.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="field">Name of the input.</param>
    /// <param name="text">New text.</param>
    internal static void Enter(MainView view, string field, string text)
    {
        var box = Interface.Find<Control>(view, box => box is TextBox or ComboBox && AutomationProperties.GetName(box) == field && box.IsEffectivelyVisible);
        _ = FocusFinder.Focus(box);
        Interface.Press(view, PhysicalKey.A, RawInputModifiers.Control);
        Interface.Type(view, text);
    }

    /// <summary>Selects columns in the open dialog.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="names">Names in the list.</param>
    internal static void Check(MainView view, params string[] names)
    {
        foreach (var name in names)
        {
            var list = Interface.Find<ListBox>(view.Shell.Dialogs, static list => list.IsEffectivelyVisible);
            var index = 0;
            while (index < list.ItemCount && (list.Items[index] as ColumnEntry)?.Name != name)
            {
                index++;
            }

            list.ScrollIntoView(index);
            list.UpdateLayout();
            Interface.Click(Interface.Find<CheckBox>(list, box => (box.DataContext as ColumnEntry)?.Name == name));
        }
    }

    /// <summary>Presses the primary button of the open dialog and waits until it closes.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="action">Text of the button.</param>
    /// <returns>Completion when the dialog has closed.</returns>
    /// <exception cref="InvalidOperationException">The dialog stays open.</exception>
    internal static async Task AcceptAsync(MainView view, string action)
    {
        Interface.Click(view.Shell.Dialogs, action);
        try
        {
            await Interface.UntilAsync(() => !view.Shell.Dialogs.IsOpen);
        }
        catch (OperationCanceledException error)
        {
            throw new InvalidOperationException(Texts(view.Shell.Dialogs), error);
        }
    }

    /// <summary>Lists the texts on the screen, so that a failure shows what the user would see.</summary>
    /// <param name="root">Search root.</param>
    /// <returns>Visible texts.</returns>
    internal static string Texts(Avalonia.Visual root)
    {
        var texts = new List<string>();
        foreach (var visual in root.GetVisualDescendants())
        {
            var text = visual is TextBlock { IsEffectivelyVisible: true } block ? block.Text : null;
            texts.Add(text ?? string.Empty);
        }

        _ = texts.RemoveAll(string.IsNullOrEmpty);
        return string.Join(" / ", texts);
    }

    /// <summary>Moves to a value of a choice. Each key can bring another list, so that the value is looked up again before the next one.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="field">Name of the input.</param>
    /// <param name="value">Text of the value.</param>
    /// <returns>Whether the value is selected in the present list.</returns>
    private static bool Choose(MainView view, string field, string value)
    {
        for (var steps = 0; Offered(view, field, value) is { } found && steps <= found.Box.ItemCount; steps++)
        {
            var (box, index) = found;
            if (!box.IsKeyboardFocusWithin)
            {
                // The form can react to the keyboard, too.
                _ = box.Focus(NavigationMethod.Tab);
            }
            else if (box.SelectedIndex == index)
            {
                return true;
            }
            else
            {
                Interface.Press(view, box.SelectedIndex < index ? PhysicalKey.ArrowDown : PhysicalKey.ArrowUp);
            }
        }

        return false;
    }

    /// <summary>Reports whether a form still reads offered values. Until then a list can belong to the table that was chosen before.</summary>
    /// <param name="box">Input of the form.</param>
    /// <returns>Whether the list can change.</returns>
    private static bool IsReading(ComboBox box) => box.FindAncestorOfType<FormView>()?.WhenLoadedAsync(CancellationToken.None).IsCompleted is false;

    /// <summary>Finds a value of a choice.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="field">Name of the input.</param>
    /// <param name="value">Text of the value.</param>
    /// <returns>The input and the index, or null while the value is not offered or the list can still change.</returns>
    private static (ComboBox Box, int Index)? Offered(MainView view, string field, string value)
    {
        foreach (var visual in view.GetVisualDescendants())
        {
            if (visual is not ComboBox { IsEffectivelyVisible: true } box || AutomationProperties.GetName(box) != field || IsReading(box))
            {
                continue;
            }

            for (var index = 0; index < box.ItemCount; index++)
            {
                if (box.Items[index]?.ToString() == value)
                {
                    return (box, index);
                }
            }
        }

        return null;
    }
}
