// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>One source column with its current wildcard expression and output label.</summary>
/// <param name="Source">Original binding, qualified when needed.</param>
/// <param name="Value">Expression to evaluate.</param>
/// <param name="Name">Visible label.</param>
/// <param name="Capture">Optional pattern match for label substitution.</param>
internal readonly record struct SqlField(string Source, string Value, string Name, string[]? Capture = null)
{
    /// <summary>Gets the name as written, for patterns and labels.</summary>
    internal string Label => SqlQuotedNames.Decode(Name);

    /// <summary>Creates a field from a source binding.</summary>
    /// <param name="source">Mapped name.</param>
    /// <returns>Original column and unqualified label.</returns>
    internal static SqlField From(string source) => new(source, source, source[(source.IndexOf('.') + 1)..]);

    /// <summary>Checks a qualified or unqualified source reference.</summary>
    /// <param name="name">Requested identifier.</param>
    /// <returns>Whether the column matches.</returns>
    internal bool Matches(string name) => Source.Equals(name, StringComparison.OrdinalIgnoreCase) || Name.Equals(name, StringComparison.OrdinalIgnoreCase)
        || (SqlQuotedNames.IsEncoded(Name) && Label.Equals(name, StringComparison.OrdinalIgnoreCase));
}
