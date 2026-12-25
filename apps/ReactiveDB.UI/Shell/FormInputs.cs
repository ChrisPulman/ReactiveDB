// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Shell;

/// <summary>Creates the controls of form fields.</summary>
/// <param name="files">File dialogs.</param>
/// <param name="changed">Called after every change of a value.</param>
internal sealed class FormInputs(Files files, Action changed)
{
    /// <summary>Space between a label, its control and the texts below.</summary>
    private const double PartGap = 3;

    /// <summary>Space above a heading.</summary>
    private const double HeadingGap = 8;

    /// <summary>Smallest height of an input for several lines.</summary>
    private const double TextHeight = 84;

    /// <summary>Largest height of an input for several lines.</summary>
    private const double LargestTextHeight = 220;

    /// <summary>Hides a password.</summary>
    private const char PasswordMark = '•';

    /// <summary>Formats that a typed number can have.</summary>
    private const NumberStyles NumberFormat = NumberStyles.Float;

    /// <summary>Creates the control of a field.</summary>
    /// <param name="field">Description.</param>
    /// <returns>The input.</returns>
    internal FormInput Create(FormField field) => field.Kind switch
    {
        FieldKind.Note => CreateText(field, Build.Text(field.Label, Palette.Muted)),
        FieldKind.Heading => CreateText(field, CreateHeading(field.Label)),
        FieldKind.Check => CreateCheck(field),
        FieldKind.Choice => CreateChoice(field),
        FieldKind.EditableChoice => CreateEditableChoice(field),
        FieldKind.Date => CreateDate(field),
        FieldKind.Columns => CreateColumns(field),
        FieldKind.OpenFile or FieldKind.SaveFile or FieldKind.Folder => CreatePath(field),
        _ => CreateBox(field),
    };

    /// <summary>Creates a heading.</summary>
    /// <param name="text">Text.</param>
    /// <returns>The label.</returns>
    private static TextBlock CreateHeading(string text)
    {
        var heading = Build.Text(text);
        heading.FontWeight = FontWeight.SemiBold;
        heading.Margin = new(0, HeadingGap, 0, 0);
        AutomationProperties.SetHeadingLevel(heading, Build.SectionLevel);
        return heading;
    }

    /// <summary>Wraps text without an input.</summary>
    /// <param name="field">Description.</param>
    /// <param name="view">Text.</param>
    /// <returns>The input, which has no value.</returns>
    private static FormInput CreateText(FormField field, Control view) => new(field, null, view, new(), static () => null, static () => null, static _ => { }, null);

    /// <summary>Surrounds a control with its label, help and problem.</summary>
    /// <param name="field">Description.</param>
    /// <param name="editor">Control that takes the keyboard.</param>
    /// <param name="content">Control with its buttons.</param>
    /// <param name="read">Reads the value.</param>
    /// <param name="reject">Explains unreadable text.</param>
    /// <param name="offer">Replaces the offered values.</param>
    /// <returns>The input.</returns>
    private static FormInput Wrap(
        FormField field,
        Control editor,
        Control content,
        Func<object?> read,
        Func<string?>? reject = null,
        Action<IReadOnlyList<FormChoice>>? offer = null)
    {
        var view = new StackPanel { Spacing = PartGap };
        if (field.Kind is not FieldKind.Check)
        {
            view.Children.Add(Build.Text(field.IsRequired && field.Default is null or "" ? $"{field.Label} (required)" : field.Label));
        }

        view.Children.Add(content);
        var note = field.Help.Length == 0 && field.Hint is null ? null : Build.Text(field.Help, Palette.Muted);
        if (note is not null)
        {
            note.IsVisible = field.Help.Length != 0;
            view.Children.Add(note);
            AutomationProperties.SetHelpText(editor, field.Help);
        }

        var problem = Build.Text(string.Empty, Palette.Danger);
        problem.IsVisible = false;
        AutomationProperties.SetLiveSetting(problem, AutomationLiveSetting.Polite);
        view.Children.Add(problem);
        AutomationProperties.SetName(editor, field.Label);
        AutomationProperties.SetIsRequiredForForm(editor, field.IsRequired);
        return new(field, editor, view, problem, read, reject ?? (static () => null), offer ?? (static _ => { }), editor as TextBox) { Note = note };
    }

    /// <summary>Reads a number typed with the separators of the user or with a period.</summary>
    /// <param name="text">Typed text.</param>
    /// <returns>The number, or null.</returns>
    private static decimal? Parse(string? text) =>
        decimal.TryParse(text, NumberFormat, CultureInfo.CurrentCulture, out var number) || decimal.TryParse(text, NumberFormat, CultureInfo.InvariantCulture, out number)
            ? number
            : null;

    /// <summary>Finds an offered value.</summary>
    /// <param name="choices">Offered values.</param>
    /// <param name="wanted">Value to select.</param>
    /// <returns>Its position, the first position for an unknown value, or -1 when nothing is offered.</returns>
    private static int Find(IReadOnlyList<FormChoice> choices, object? wanted)
    {
        for (var index = 0; index < choices.Count; index++)
        {
            if (Equals(choices[index].Result, wanted))
            {
                return index;
            }
        }

        return choices.Count == 0 ? -1 : 0;
    }

    /// <summary>Finds the choice that is selected whenever it is offered.</summary>
    /// <param name="choices">Offered values.</param>
    /// <returns>Its position, or -1.</returns>
    private static int Start(IReadOnlyList<FormChoice> choices)
    {
        for (var index = 0; index < choices.Count; index++)
        {
            if (choices[index].IsChecked)
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>Formats the first value of a text input.</summary>
    /// <param name="value">Value.</param>
    /// <returns>Text.</returns>
    private static string FirstText(object? value) => value switch
    {
        null => string.Empty,
        IFormattable number => number.ToString(null, CultureInfo.CurrentCulture),
        _ => value.ToString() ?? string.Empty,
    };

    /// <summary>Creates a text, number or password input.</summary>
    /// <param name="field">Description.</param>
    /// <returns>The input.</returns>
    private FormInput CreateBox(FormField field)
    {
        var box = new TextBox { Text = FirstText(field.Default), PlaceholderText = field.Placeholder };
        if (field.Kind is FieldKind.Password)
        {
            box.PasswordChar = PasswordMark;
        }

        if (field.Kind is FieldKind.MultiLine)
        {
            box.AcceptsReturn = true;
            box.TextWrapping = TextWrapping.Wrap;
            box.MinHeight = TextHeight;
            box.MaxHeight = LargestTextHeight;
            box.VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Top;
        }

        box.TextChanged += (_, _) => changed();
        return field.Kind switch
        {
            FieldKind.Number => Wrap(
                field,
                box,
                box,
                () => Parse(box.Text),
                () => string.IsNullOrWhiteSpace(box.Text) || Parse(box.Text) is not null ? null : $"\"{box.Text}\" is not a number."),
            FieldKind.Text when !field.KeepsSpaces => Wrap(field, box, box, () => box.Text?.Trim()),
            _ => Wrap(field, box, box, () => box.Text),
        };
    }

    /// <summary>Creates a yes or no option.</summary>
    /// <param name="field">Description.</param>
    /// <returns>The input.</returns>
    private FormInput CreateCheck(FormField field)
    {
        // The margin keeps the frame of the keyboard focus away from the last letter.
        var label = Build.Text(field.Label);
        label.Margin = new(0, 0, Build.Gap, 0);
        var check = new CheckBox { Content = label, IsChecked = field.Default is true };
        check.IsCheckedChanged += (_, _) => changed();
        return Wrap(field, check, check, () => check.IsChecked is true);
    }

    /// <summary>Creates a choice.</summary>
    /// <param name="field">Description.</param>
    /// <returns>The input.</returns>
    private FormInput CreateChoice(FormField field)
    {
        var box = new ComboBox { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch, PlaceholderText = field.Placeholder };
        var detail = Build.Text(string.Empty, Palette.Muted);
        var input = Wrap(field, box, new StackPanel { Spacing = PartGap, Children = { box, detail } }, () => (box.SelectedItem as FormChoice)?.Result, null, Offer);
        Offer(field.Choices);
        Explain();
        box.SelectionChanged += (_, _) =>
        {
            Explain();
            changed();
        };
        return input;

        void Explain()
        {
            detail.Text = (box.SelectedItem as FormChoice)?.Detail ?? string.Empty;
            detail.IsVisible = detail.Text.Length != 0;
            AutomationProperties.SetHelpText(box, $"{detail.Text} {field.Help}".Trim());
        }

        void Offer(IReadOnlyList<FormChoice> choices)
        {
            var wanted = (box.SelectedItem as FormChoice)?.Result ?? field.Default;
            box.ItemsSource = choices;
            box.SelectedIndex = Start(choices) is >= 0 and var start ? start : Find(choices, wanted);
        }
    }

    /// <summary>Creates text with suggestions.</summary>
    /// <param name="field">Description.</param>
    /// <returns>The input.</returns>
    private FormInput CreateEditableChoice(FormField field)
    {
        var box = new ComboBox
        {
            IsEditable = true,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
            PlaceholderText = field.Placeholder,
            ItemsSource = field.Choices,
            Text = FirstText(field.Default),
        };
        box.PropertyChanged += (_, e) =>
        {
            if (e.Property == ComboBox.TextProperty)
            {
                changed();
            }
        };
        return Wrap(field, OpenListKeys.Add(box), box, () => box.Text?.Trim(), null, Offer);

        void Offer(IReadOnlyList<FormChoice> choices)
        {
            var text = string.IsNullOrWhiteSpace(box.Text) && Start(choices) is >= 0 and var start ? choices[start].Text : box.Text;
            box.ItemsSource = choices;
            box.Text = text;
        }
    }

    /// <summary>Creates a date input.</summary>
    /// <param name="field">Description.</param>
    /// <returns>The input.</returns>
    private FormInput CreateDate(FormField field)
    {
        var picker = new CalendarDatePicker
        {
            SelectedDate = (field.Default as DateOnly?)?.ToDateTime(TimeOnly.MinValue),
            SelectedDateFormat = CalendarDatePickerFormat.Short,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
        };
        picker.SelectedDateChanged += (_, _) => changed();
        return Wrap(field, picker, picker, () => picker.SelectedDate is { } date ? DateOnly.FromDateTime(date) : null);
    }

    /// <summary>Creates a column list.</summary>
    /// <param name="field">Description.</param>
    /// <returns>The input.</returns>
    private FormInput CreateColumns(FormField field)
    {
        var picker = ColumnPicker.Create(field.Label, changed);
        picker.Offer(field.Choices);
        return Wrap(field, picker, picker, () => picker.Selected, null, picker.Offer);
    }

    /// <summary>Creates a path input with a button that opens the system dialog.</summary>
    /// <param name="field">Description.</param>
    /// <returns>The input.</returns>
    private FormInput CreatePath(FormField field)
    {
        var box = new TextBox { Text = FirstText(field.Default), PlaceholderText = field.Placeholder };
        box.TextChanged += (_, _) =>
        {
            ShowEnd();
            changed();
        };
        ShowEnd();
        var browse = Build.Action("Browse…", $"Choose: {field.Label}", () => _ = BrowseAsync(field, box));

        // The path comes first, so that Enter accepts a suggested one instead of opening the system dialog.
        var line = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = Build.Gap };
        line.Children.Add(Build.Placed(box, 0, 0));
        line.Children.Add(Build.Placed(browse, 0, 1));
        return Wrap(field, box, line, () => box.Text?.Trim());

        // The name of the file says more than the first folders of its path.
        void ShowEnd()
        {
            if (!box.IsFocused)
            {
                box.CaretIndex = box.Text?.Length ?? 0;
            }
        }
    }

    /// <summary>Opens the system dialog.</summary>
    /// <param name="field">Description.</param>
    /// <param name="box">Receives the path.</param>
    /// <returns>Completion of the dialog.</returns>
    private async Task BrowseAsync(FormField field, TextBox box)
    {
        var path = field.Kind switch
        {
            FieldKind.Folder => await files.OpenFolderAsync(field.Label),
            FieldKind.OpenFile => await files.OpenAsync(field.Label, field.FileTypes),
            _ => await files.SaveAsync(field.Label, Path.GetFileNameWithoutExtension(box.Text) ?? string.Empty, FirstExtensions(field.FileTypes)),
        };
        if (path is not null)
        {
            box.Text = path;
        }

        _ = box.Focus();

        static (string Name, string Extension)[] FirstExtensions(IReadOnlyList<(string Name, string[] Extensions)> types)
        {
            var result = new (string Name, string Extension)[types.Count];
            for (var index = 0; index < result.Length; index++)
            {
                result[index] = (types[index].Name, types[index].Extensions[0]);
            }

            return result;
        }
    }
}
