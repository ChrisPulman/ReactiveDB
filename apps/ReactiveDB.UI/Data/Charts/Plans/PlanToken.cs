// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Charts.Plans;

/// <summary>A word, name, text or symbol of a statement.</summary>
/// <param name="Text">Text without quotes around a name.</param>
/// <param name="Kind">Kind of the token.</param>
/// <param name="Depth">Number of open parentheses.</param>
internal readonly record struct PlanToken(string Text, SqlTokenKind Kind, int Depth)
{
    /// <summary>Gets a value indicating whether the token can be a name.</summary>
    internal bool IsName => Kind is SqlTokenKind.Name || (Kind is SqlTokenKind.Word && !char.IsAsciiDigit(Text[0]));

    /// <summary>Compares the token with a keyword or symbol.</summary>
    /// <param name="keyword">Keyword or symbol.</param>
    /// <returns><see langword="false"/> for quoted names and texts.</returns>
    internal bool Is(string keyword) => Kind is SqlTokenKind.Word or SqlTokenKind.Symbol && Text.Equals(keyword, StringComparison.OrdinalIgnoreCase);
}
