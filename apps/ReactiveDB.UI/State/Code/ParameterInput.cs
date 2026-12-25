// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.UI.State.Code;

/// <summary>What the user entered for a parameter.</summary>
/// <param name="Text">Typed text.</param>
/// <param name="Type">Selected type.</param>
internal sealed record ParameterInput(string Text, ParameterType Type)
{
    /// <summary>Date formats, from the shortest one.</summary>
    private static readonly string[] DateFormats =
        ["yyyy-MM-dd", "yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm:ss.FFFFFFF", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-ddTHH:mm:ss.FFFFFFF"];

    /// <summary>Gets the names of the types in the order of their numbers.</summary>
    internal static IReadOnlyList<string> TypeNames { get; } = ["Automatic", "Text", "Number", "Date", "True or false", "NULL"];

    /// <summary>Converts the text to a value.</summary>
    /// <returns>The value, or null for NULL.</returns>
    /// <exception cref="InputException">The text does not fit to the type.</exception>
    internal object? Value() => Type switch
    {
        ParameterType.Null => null,
        ParameterType.Text => Text,
        ParameterType.Number => Number() ?? throw new InputException($"'{Text}' is not a number. Write decimals after a dot, for example 12.5."),
        ParameterType.Date => Date() ?? throw new InputException($"'{Text}' is not a date. Write it like 2026-12-31 or 2026-12-31 23:59:00."),
        ParameterType.Logical => Logical() ?? throw new InputException($"'{Text}' is not true or false."),
        _ => Guess(),
    };

    /// <summary>Selects the type that the text looks like.</summary>
    /// <returns>The value.</returns>
    private object Guess()
    {
        if (Number() is { } number)
        {
            return number;
        }

        if (Date() is { } date)
        {
            return date;
        }

        return Logical() is { } logical ? logical : Text;
    }

    /// <summary>Reads a number.</summary>
    /// <returns>An integer or decimal number, or null.</returns>
    private object? Number()
    {
        var text = Text.AsSpan().Trim();
        if (long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var whole))
        {
            // Codes such as 007 are not numbers.
            return text.Length > 1 && text[0] is '0' && Type is ParameterType.Automatic ? null : whole;
        }

        if (decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var exact))
        {
            return exact;
        }

        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var approximate) && double.IsFinite(approximate) ? approximate : null;
    }

    /// <summary>Reads a date.</summary>
    /// <returns>The date, or null.</returns>
    private DateTime? Date() => DateTime.TryParseExact(Text.Trim(), DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    /// <summary>Reads a logical value.</summary>
    /// <returns>The value, or null.</returns>
    private bool? Logical() => bool.TryParse(Text.Trim(), out var value) ? value : null;
}
