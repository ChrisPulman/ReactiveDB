// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Code;

/// <summary>A function that an editor can offer and explain.</summary>
/// <param name="Name">Name.</param>
/// <param name="Category">Group in the function reference.</param>
/// <param name="Signatures">Accepted arguments with the type of the result, one text for each form.</param>
/// <param name="Description">What it does, or an empty text.</param>
/// <param name="Example">Statement that shows its use, or an empty text.</param>
internal sealed record CodeFunction(string Name, string Category, IReadOnlyList<string> Signatures, string Description, string Example)
{
    /// <summary>Category of functions that return rows.</summary>
    internal const string Tables = "Tables";

    /// <summary>Category of functions that return the rows of files.</summary>
    internal const string Files = "Files in the working folder";

    /// <summary>Category of macros and functions that were created in the database.</summary>
    internal const string Own = "In this database";

    /// <summary>Gets a value indicating whether the function stands in FROM.</summary>
    internal bool IsTable => Category is Tables or Files;

    /// <summary>Gets what an editor inserts: the name and the start of the arguments.</summary>
    internal string Start => IsWord ? Name : $"{Name}(";

    /// <summary>Gets a value indicating whether the function is a word such as current_date, which is written without parentheses.</summary>
    internal bool IsWord => !Signatures[0].StartsWith($"{Name}(", StringComparison.Ordinal);
}
