// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using ReactiveDB.UI.Data.Web;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Shell;

/// <summary>A field with its control on the screen.</summary>
/// <param name="Field">Description.</param>
/// <param name="Editor">Control that takes the keyboard, or null for text.</param>
/// <param name="View">Label, control, help and problem.</param>
/// <param name="Problem">Problem shown below the control.</param>
/// <param name="Read">Reads the value, or null when it is empty.</param>
/// <param name="Reject">Returns the reason that the text cannot be read as a value, or null.</param>
/// <param name="Offer">Replaces the offered values. A choice of the user stays, or nothing is chosen when it is no longer offered.</param>
/// <param name="Box">Text input that can show a suggestion, or null.</param>
internal sealed record FormInput(
    FormField Field,
    Control? Editor,
    Control View,
    TextBlock Problem,
    Func<object?> Read,
    Func<string?> Reject,
    Action<IReadOnlyList<FormChoice>> Offer,
    TextBox? Box)
{
    /// <summary>Problem of a list in which nothing is chosen.</summary>
    internal const string NoChoice = "Choose a value.";

    /// <summary>Gets the sentence below the control, or null when the field has none.</summary>
    internal TextBlock? Note { get; init; }

    /// <summary>Gets a function that reads the text of the chosen entry, or null for other fields. The same table can be another value after the next read, but its text is the same.</summary>
    internal Func<string?>? Shown { get; init; }

    /// <summary>Gets the action that runs before the offered values are read for something else, such as another table, or null.</summary>
    internal Action? Renew { get; init; }

    /// <summary>Shows a suggestion unless the user has typed something else.</summary>
    /// <param name="text">Suggestion.</param>
    internal void Propose(string text)
    {
        // The latest suggestion is kept beside the input, so that text typed by the user is recognized.
        var latest = Box?.Tag as string ?? string.Empty;
        if (Box is null || text == latest || (Box.Text ?? string.Empty) != latest)
        {
            return;
        }

        Box.Tag = text;
        Box.Text = text;
        if (Box.IsKeyboardFocusWithin)
        {
            // What the user types next replaces the suggestion.
            Box.SelectAll();
        }
    }

    /// <summary>Shows the sentence that suits the other values.</summary>
    /// <param name="text">Sentence, or an empty string for none.</param>
    internal void Explain(string text)
    {
        if (Note is not { } note || note.Text == text)
        {
            return;
        }

        note.Text = text;
        note.IsVisible = text.Length != 0;
        AutomationProperties.SetHelpText(Editor!, text);
    }

    /// <summary>Finds the first problem of the value.</summary>
    /// <param name="values">All values.</param>
    /// <returns>The problem, or null.</returns>
    internal string? Check(FormValues values)
    {
        if (Reject() is { } reason)
        {
            return reason;
        }

        var value = values[Field.Id];
        var limit = value switch
        {
            null or "" or IReadOnlyList<string> { Count: 0 } => Field.IsRequired ? Missing() : null,
            decimal number => Range(number),
            string path when Field.Kind is FieldKind.SaveFile && OperatingSystem.IsWindows() => LocalNames.WindowsProblem(path),
            _ => null,
        };
        return limit ?? Field.Validate?.Invoke(values);
    }

    /// <summary>Shows or hides the problem.</summary>
    /// <param name="text">Problem, or null.</param>
    internal void Show(string? text)
    {
        Problem.Text = text;
        Problem.IsVisible = text is not null;
    }

    /// <summary>Moves the keyboard to the control.</summary>
    internal void Focus()
    {
        if (Editor is not { } editor)
        {
            return;
        }

        editor.BringIntoView();
        _ = FocusFinder.Focus(editor);
    }

    /// <summary>Explains a missing value.</summary>
    /// <returns>The problem.</returns>
    private string Missing() => Field.Kind switch
    {
        FieldKind.Columns => "Select at least one column.",
        FieldKind.Choice or FieldKind.Date => NoChoice,
        FieldKind.OpenFile or FieldKind.SaveFile => "Choose a file.",
        FieldKind.Folder => "Choose a folder.",
        _ => "Enter a value.",
    };

    /// <summary>Checks the limits of a number.</summary>
    /// <param name="number">Number.</param>
    /// <returns>The problem, or null.</returns>
    private string? Range(decimal number)
    {
        if (Field.IsWhole && number != decimal.Truncate(number))
        {
            return "Enter a whole number.";
        }

        var fits = number >= (Field.Minimum ?? decimal.MinValue) && number <= (Field.Maximum ?? decimal.MaxValue);
        return Field switch
        {
            _ when fits => null,
            { Minimum: { } low, Maximum: { } high } => $"Enter a number from {low:0.##} to {high:0.##}.",
            { Minimum: { } low } => $"Enter {low:0.##} or more.",
            _ => $"Enter {Field.Maximum:0.##} or less.",
        };
    }
}
