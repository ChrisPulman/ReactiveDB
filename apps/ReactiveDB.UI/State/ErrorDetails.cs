// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State;

/// <summary>A failure explained for the user.</summary>
/// <param name="Message">What went wrong, as a complete sentence.</param>
/// <param name="Hint">What to do next, or null.</param>
/// <param name="Original">Text of the source.</param>
/// <param name="Position">Zero-based character in the script, or -1 when the place is not known.</param>
/// <param name="Length">Characters that belong to the mistake.</param>
internal sealed record ErrorDetails(string Message, string? Hint, string Original, int Position = -1, int Length = 0)
{
    /// <summary>Gets a value indicating whether a list of known names can improve the advice.</summary>
    internal bool CanSuggest { get; init; }
}
