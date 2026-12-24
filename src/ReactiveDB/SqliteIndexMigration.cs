// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Describes an explicit SQLite index before catalog migration.</summary>
/// <param name="Index">Original schema entry including the source definition.</param>
/// <param name="CanRebuild">Whether the definition qualifies for rebuilding as a destination column index.</param>
/// <remarks>Inspection does not read table data or check destination conflicts.</remarks>
[System.Diagnostics.DebuggerDisplay("{Index.Name}, CanRebuild = {CanRebuild}")]
public sealed record SqliteIndexMigration(SqliteSchemaEntry Index, bool CanRebuild);
