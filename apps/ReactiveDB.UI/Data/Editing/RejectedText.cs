// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Editing;

/// <summary>Typed text that is not a value of its column. The cell keeps it until the person corrects it.</summary>
/// <param name="text">Typed text.</param>
/// <param name="error">What to type instead.</param>
internal sealed class RejectedText(string text, string error)
{
    /// <summary>Gets the reason why the text cannot be stored.</summary>
    internal string Error { get; } = error;

    /// <inheritdoc/>
    public override string ToString() => text;
}
