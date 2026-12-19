// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace ReactiveDB;

/// <summary>A schema catalog entry in a standalone SQLite snapshot.</summary>
/// <param name="Type">Object type.</param>
/// <param name="Name">Object name.</param>
/// <param name="TableName">Owning table.</param>
/// <param name="RootPage">Root page, or zero for objects without storage.</param>
/// <param name="Sql">Original definition, when available.</param>
[DebuggerDisplay("{Type}: {Name}")]
public sealed record SqliteSchemaEntry(string Type, string Name, string TableName, uint RootPage, string? Sql);
