// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Shell;

/// <summary>The values of a form at one moment. Worker threads can read it.</summary>
/// <param name="values">Values by field identifier.</param>
internal sealed class FormValues(IReadOnlyDictionary<string, object?> values)
{
    /// <summary>Gets a value without a conversion.</summary>
    /// <param name="id">Field identifier.</param>
    /// <returns>The value, or null when it is empty.</returns>
    internal object? this[string id] => values.GetValueOrDefault(id);

    /// <summary>Gets text, a path, or the text of an editable choice.</summary>
    /// <param name="id">Field identifier.</param>
    /// <returns>The text without surrounding spaces, or an empty string. Passwords, long text and fields that keep spaces are returned as typed.</returns>
    internal string Text(string id) => this[id]?.ToString() ?? string.Empty;

    /// <summary>Gets a number.</summary>
    /// <param name="id">Field identifier.</param>
    /// <returns>The number, or null when the input is empty.</returns>
    internal decimal? Number(string id) => this[id] as decimal?;

    /// <summary>Gets a whole number.</summary>
    /// <param name="id">Field identifier.</param>
    /// <param name="missing">Value of an empty input.</param>
    /// <returns>The number.</returns>
    internal long Whole(string id, long missing = 0) => Number(id) is { } number ? decimal.ToInt64(number) : missing;

    /// <summary>Gets a yes or no option.</summary>
    /// <param name="id">Field identifier.</param>
    /// <returns>Whether it is selected.</returns>
    internal bool Flag(string id) => this[id] is true;

    /// <summary>Gets a date.</summary>
    /// <param name="id">Field identifier.</param>
    /// <returns>The date, or null.</returns>
    internal DateOnly? Date(string id) => this[id] as DateOnly?;

    /// <summary>Gets the value of a choice.</summary>
    /// <typeparam name="T">Value type.</typeparam>
    /// <param name="id">Field identifier.</param>
    /// <returns>The value, or the default when nothing is selected.</returns>
    internal T? Choice<T>(string id) => this[id] is T value ? value : default;

    /// <summary>Gets the selected columns.</summary>
    /// <param name="id">Field identifier.</param>
    /// <returns>Names in the chosen order.</returns>
    internal IReadOnlyList<string> Columns(string id) => this[id] as IReadOnlyList<string> ?? [];
}
