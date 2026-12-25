// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Native;

/// <summary>A statement that can run directly on one database.</summary>
/// <param name="Catalog">Attached database, or null for the primary one.</param>
/// <param name="Sql">Statement without the database name.</param>
internal sealed record NativeTarget(string? Catalog, string Sql);
