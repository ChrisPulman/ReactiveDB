// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>A primary key or unique constraint.</summary>
/// <param name="Name">Constraint name, or null when the source did not name it.</param>
/// <param name="IsPrimary">Whether it identifies the row.</param>
/// <param name="Columns">Columns in key order.</param>
internal sealed record KeyModel(string? Name, bool IsPrimary, IReadOnlyList<string> Columns)
{
    /// <summary>Gets how SQL Server stores the key when that differs from what it does by itself, or null.</summary>
    internal string? Method { get; init; }
}
