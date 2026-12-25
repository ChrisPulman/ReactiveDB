// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Media;

namespace ReactiveDB.UI.Views.Guides;

/// <summary>Something that a person can do without SQL, or a saved question.</summary>
/// <param name="Icon">Picture that all entries of a group share.</param>
/// <param name="Title">What it does.</param>
/// <param name="Text">When it helps, in one sentence.</param>
/// <param name="Group">Name of the group.</param>
/// <param name="Open">Opens it.</param>
internal sealed record GuideEntry(Geometry Icon, string Title, string Text, string Group, Action Open)
{
    /// <summary>Gets what identifies the entry when the entries are listed again.</summary>
    internal object Key => (Group, Title);

    /// <summary>Gets other words that the search finds.</summary>
    internal string Words { get; init; } = string.Empty;

    /// <summary>Gets the action that deletes the entry, or null.</summary>
    internal Action? Delete { get; init; }

    /// <inheritdoc/>
    public override string ToString() => $"{Title}, {Text}";
}
