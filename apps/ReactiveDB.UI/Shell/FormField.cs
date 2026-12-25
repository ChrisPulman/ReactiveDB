// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Shell;

/// <summary>Describes one part of a form. Use <c>with</c> to set the optional parts.</summary>
/// <param name="Kind">Input type.</param>
/// <param name="Id">Name of the value, or an empty string for text without an input.</param>
/// <param name="Label">Label in sentence case, or the text of a note or heading.</param>
internal sealed record FormField(FieldKind Kind, string Id, string Label)
{
    /// <summary>Gets one sentence below the input.</summary>
    internal string Help { get; init; } = string.Empty;

    /// <summary>Gets a function that writes the sentence below the input from other values, or null when it is always <see cref="Help"/>.</summary>
    internal Func<FormValues, string>? Hint { get; init; }

    /// <summary>Gets an example shown in an empty input.</summary>
    internal string Placeholder { get; init; } = string.Empty;

    /// <summary>Gets the first value: text, a number, a Boolean value, a <see cref="DateOnly"/>, or the value of a choice.</summary>
    internal object? Default { get; init; }

    /// <summary>Gets a value indicating whether the form needs a value.</summary>
    internal bool IsRequired { get; init; }

    /// <summary>Gets a value indicating whether spaces at both ends of a line of text belong to the value, such as those of a separator.</summary>
    internal bool KeepsSpaces { get; init; }

    /// <summary>Gets a value indicating whether a number must not have a fraction.</summary>
    internal bool IsWhole { get; init; }

    /// <summary>Gets the smallest number, or null.</summary>
    internal decimal? Minimum { get; init; }

    /// <summary>Gets the largest number, or null.</summary>
    internal decimal? Maximum { get; init; }

    /// <summary>Gets the offered values or columns.</summary>
    internal IReadOnlyList<FormChoice> Choices { get; init; } = [];

    /// <summary>Gets a function that reads the offered values or columns on a worker thread, or null.</summary>
    internal Func<FormValues, CancellationToken, Task<IReadOnlyList<FormChoice>>>? Load { get; init; }

    /// <summary>Gets a value indicating whether <see cref="Load"/> runs when the user opens the list of a choice, instead of after every change.</summary>
    internal bool LoadsWhenOpened { get; init; }

    /// <summary>Gets the fields whose changes make <see cref="Load"/> run again.</summary>
    internal IReadOnlyList<string> DependsOn { get; init; } = [];

    /// <summary>Gets file types as names and extensions with periods.</summary>
    internal IReadOnlyList<(string Name, string[] Extensions)> FileTypes { get; init; } = [];

    /// <summary>Gets a function that returns a problem with the value, or null when it is valid.</summary>
    internal Func<FormValues, string?>? Validate { get; init; }

    /// <summary>Gets a function that tells whether the field is needed for the other values, or null when it always is.</summary>
    internal Func<FormValues, bool>? IsVisible { get; init; }

    /// <summary>Gets a function that writes the text of the field from other values until the user changes it, or null.</summary>
    internal Func<FormValues, string>? Suggest { get; init; }

    /// <summary>Gets a value indicating whether the field accepts a value.</summary>
    internal bool IsInput => Kind is not (FieldKind.Note or FieldKind.Heading);

    /// <summary>Describes a line of text.</summary>
    /// <param name="id">Value name.</param>
    /// <param name="label">Label.</param>
    /// <param name="value">First value.</param>
    /// <returns>The field.</returns>
    internal static FormField Text(string id, string label, string value = "") => new(FieldKind.Text, id, label) { Default = value };

    /// <summary>Describes several lines of text.</summary>
    /// <param name="id">Value name.</param>
    /// <param name="label">Label.</param>
    /// <param name="value">First value.</param>
    /// <returns>The field.</returns>
    internal static FormField MultiLine(string id, string label, string value = "") => new(FieldKind.MultiLine, id, label) { Default = value };

    /// <summary>Describes a number.</summary>
    /// <param name="id">Value name.</param>
    /// <param name="label">Label.</param>
    /// <param name="value">First value, or null for an empty input.</param>
    /// <returns>The field.</returns>
    internal static FormField Number(string id, string label, decimal? value = null) => new(FieldKind.Number, id, label) { Default = value };

    /// <summary>Describes a choice between values. The first one is selected unless a default is set.</summary>
    /// <param name="id">Value name.</param>
    /// <param name="label">Label.</param>
    /// <param name="choices">Offered values.</param>
    /// <returns>The field.</returns>
    internal static FormField Choice(string id, string label, params FormChoice[] choices) => new(FieldKind.Choice, id, label) { Choices = choices };

    /// <summary>Describes text with suggestions.</summary>
    /// <param name="id">Value name.</param>
    /// <param name="label">Label.</param>
    /// <param name="choices">Suggestions.</param>
    /// <returns>The field.</returns>
    internal static FormField EditableChoice(string id, string label, params FormChoice[] choices) =>
        new(FieldKind.EditableChoice, id, label) { Choices = choices };

    /// <summary>Describes a yes or no option.</summary>
    /// <param name="id">Value name.</param>
    /// <param name="label">Label.</param>
    /// <param name="value">First value.</param>
    /// <returns>The field.</returns>
    internal static FormField Check(string id, string label, bool value = false) => new(FieldKind.Check, id, label) { Default = value };

    /// <summary>Describes a date.</summary>
    /// <param name="id">Value name.</param>
    /// <param name="label">Label.</param>
    /// <param name="value">First value, or null.</param>
    /// <returns>The field.</returns>
    internal static FormField Date(string id, string label, DateOnly? value = null) => new(FieldKind.Date, id, label) { Default = value };

    /// <summary>Describes a password.</summary>
    /// <param name="id">Value name.</param>
    /// <param name="label">Label.</param>
    /// <returns>The field.</returns>
    internal static FormField Password(string id, string label) => new(FieldKind.Password, id, label);

    /// <summary>Describes an existing file.</summary>
    /// <param name="id">Value name.</param>
    /// <param name="label">Label.</param>
    /// <param name="types">File types as names and extensions.</param>
    /// <returns>The field.</returns>
    internal static FormField OpenFile(string id, string label, params (string Name, string[] Extensions)[] types) =>
        new(FieldKind.OpenFile, id, label) { FileTypes = types };

    /// <summary>Describes a file to write.</summary>
    /// <param name="id">Value name.</param>
    /// <param name="label">Label.</param>
    /// <param name="types">File types as names and extensions.</param>
    /// <returns>The field.</returns>
    internal static FormField SaveFile(string id, string label, params (string Name, string[] Extensions)[] types) =>
        new(FieldKind.SaveFile, id, label) { FileTypes = types };

    /// <summary>Describes an existing folder.</summary>
    /// <param name="id">Value name.</param>
    /// <param name="label">Label.</param>
    /// <returns>The field.</returns>
    internal static FormField Folder(string id, string label) => new(FieldKind.Folder, id, label);

    /// <summary>Describes a selection of columns with their order.</summary>
    /// <param name="id">Value name.</param>
    /// <param name="label">Label.</param>
    /// <param name="columns">Columns in their first order.</param>
    /// <returns>The field.</returns>
    internal static FormField Columns(string id, string label, params FormChoice[] columns) => new(FieldKind.Columns, id, label) { Choices = columns };

    /// <summary>Describes a paragraph.</summary>
    /// <param name="text">Text.</param>
    /// <returns>The field.</returns>
    internal static FormField Note(string text) => new(FieldKind.Note, string.Empty, text);

    /// <summary>Describes the heading of the following fields.</summary>
    /// <param name="text">Text.</param>
    /// <returns>The field.</returns>
    internal static FormField Heading(string text) => new(FieldKind.Heading, string.Empty, text);
}
