// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Media;

namespace ReactiveDB.UI.Shell;

/// <summary>A choice in the command palette.</summary>
/// <param name="Title">Text to search.</param>
/// <param name="Detail">Target, location or kind.</param>
/// <param name="Icon">Kind shown as a shape.</param>
/// <param name="Run">Action.</param>
internal sealed record PaletteEntry(string Title, string Detail, Geometry Icon, Func<Task> Run)
{
    /// <summary>Gets the shortcut, or an empty string.</summary>
    internal string Keys { get; init; } = string.Empty;

    /// <summary>Gets another title that finds the choice, such as the one that does not name the target, or an empty string.</summary>
    internal string OtherTitle { get; init; } = string.Empty;

    /// <summary>Gets a sentence whose words find the choice when its titles do not match, or an empty string.</summary>
    internal string Tip { get; init; } = string.Empty;

    /// <summary>Gets a value indicating whether the action can run now. Others explain what is missing.</summary>
    internal bool IsReady { get; init; } = true;

    /// <summary>Gets the score added to a match, so that commands precede tables with similar names.</summary>
    internal int Boost { get; init; }

    /// <summary>Returns the accessible name of the row.</summary>
    /// <returns>Title, detail and shortcut.</returns>
    public override string ToString() => $"{Title}{(Detail.Length == 0 ? string.Empty : $", {Detail}")}{(Keys.Length == 0 ? string.Empty : $", {Keys}")}";

    /// <summary>Compares the choice with typed letters.</summary>
    /// <param name="text">Typed letters.</param>
    /// <returns>Higher values for better matches, or <see cref="FuzzyMatch.None"/>.</returns>
    internal int Score(string text)
    {
        var score = Math.Max(FuzzyMatch.Score(text, Title), FuzzyMatch.Score(text, OtherTitle));
        return score == FuzzyMatch.None ? FuzzyMatch.ScoreWords(text, Tip) : score;
    }
}
