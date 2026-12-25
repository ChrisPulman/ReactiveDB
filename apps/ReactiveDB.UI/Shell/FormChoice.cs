// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Shell;

/// <summary>A value offered by a form.</summary>
/// <param name="Text">Display text, or the exact column name.</param>
/// <param name="Value">Value returned by the form, or null to return the text.</param>
/// <param name="Detail">Secondary text, such as a column type.</param>
/// <param name="IsChecked">Whether the column starts selected in a list of columns, or a loaded choice is selected instead of the earlier one.</param>
internal sealed record FormChoice(string Text, object? Value = null, string Detail = "", bool IsChecked = false)
{
    /// <summary>Gets the value returned by the form.</summary>
    internal object Result => Value ?? Text;

    /// <summary>Returns the display text, which a drop-down shows.</summary>
    /// <returns>The text.</returns>
    public override string ToString() => Text;

    /// <summary>Creates choices whose text is their value.</summary>
    /// <param name="texts">Display texts.</param>
    /// <returns>The choices.</returns>
    internal static FormChoice[] From(params ReadOnlySpan<string> texts)
    {
        var choices = new FormChoice[texts.Length];
        for (var index = 0; index < choices.Length; index++)
        {
            choices[index] = new(texts[index]);
        }

        return choices;
    }
}
