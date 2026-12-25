// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Editing;

/// <summary>The outcome of converting typed text.</summary>
/// <param name="Value">Typed value, or null when the text was rejected.</param>
/// <param name="Error">What to type instead, or null when the text was accepted.</param>
internal readonly record struct ParsedValue(object? Value, string? Error)
{
    /// <summary>Gets a value indicating whether the text was accepted.</summary>
    internal bool IsValid => Error is null;

    /// <summary>Creates an accepted value.</summary>
    /// <param name="value">Typed value.</param>
    /// <returns>The outcome.</returns>
    internal static ParsedValue Accept(object value) => new(value, null);

    /// <summary>Creates a rejection.</summary>
    /// <param name="error">What to type instead.</param>
    /// <returns>The outcome.</returns>
    internal static ParsedValue Reject(string error) => new(null, error);
}
