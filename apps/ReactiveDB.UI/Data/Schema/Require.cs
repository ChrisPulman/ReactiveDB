// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Rejects definitions with messages that can be shown next to the field that caused them.</summary>
internal static class Require
{
    /// <summary>Rejects a definition that breaks a rule.</summary>
    /// <param name="isValid">Whether the rule is kept.</param>
    /// <param name="message">Sentence that says what to change.</param>
    /// <exception cref="ArgumentException">The rule is broken.</exception>
    internal static void That([DoesNotReturnIf(false)] bool isValid, string message)
    {
        if (!isValid)
        {
            throw new ArgumentException(message);
        }
    }

    /// <summary>Rejects missing text.</summary>
    /// <param name="text">Entered text, or null.</param>
    /// <param name="message">Sentence that says what to enter.</param>
    /// <returns>The text without surrounding white space.</returns>
    /// <exception cref="ArgumentException">Nothing was entered.</exception>
    internal static string Text(string? text, string message)
    {
        That(!string.IsNullOrWhiteSpace(text), message);
        return text.Trim();
    }
}
