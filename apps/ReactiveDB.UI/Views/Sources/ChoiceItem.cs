// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Views.Sources;

/// <summary>One of several ways to continue.</summary>
/// <param name="Title">Short name.</param>
/// <param name="Detail">What happens, or an example.</param>
/// <param name="Value">Value of the choice, or null.</param>
internal sealed record ChoiceItem(string Title, string Detail, object? Value = null)
{
    /// <summary>Returns the accessible name of the row.</summary>
    /// <returns>The title with its explanation.</returns>
    public override string ToString() => Detail.Length == 0 ? Title : $"{Title}. {Detail}";
}
