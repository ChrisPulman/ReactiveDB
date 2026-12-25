// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Code;

/// <summary>A statement that destroys something at once.</summary>
/// <param name="Verb">What it does, such as Delete or Drop table.</param>
/// <param name="Name">Affected object with its schema and database, from the largest to the smallest part.</param>
/// <param name="RemovesRows">Whether it affects the rows of a table, so that their number matters.</param>
internal sealed record CodeRisk(string Verb, IReadOnlyList<string> Name, bool RemovesRows)
{
    /// <summary>Gets a value indicating whether it changes the structure. MySQL and MariaDB then save the open transaction at once.</summary>
    internal bool ChangesStructure { get; init; }

    /// <summary>Gets the name of the object without its schema.</summary>
    internal string Target => Name.Count == 0 ? "the object" : Name[^1];
}
