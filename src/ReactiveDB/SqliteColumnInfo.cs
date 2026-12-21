// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace ReactiveDB;

/// <summary>Describes a SQLite table column and its record placement.</summary>
/// <param name="Name">Column name.</param>
/// <param name="DeclaredType">Declared SQL type.</param>
/// <param name="Affinity">Resolved SQLite affinity.</param>
/// <param name="Ordinal">Zero-based declaration position.</param>
/// <param name="StorageOrdinal">Zero-based record position.</param>
/// <param name="PrimaryKeyOrdinal">One-based primary key position,
/// or zero.</param>
/// <param name="IsRowIdAlias">Whether the column aliases the row identifier.</param>
/// <param name="IsNotNull">Whether null values are prohibited.</param>
/// <param name="DefaultSql">Default value SQL,
/// when declared.</param>
[DebuggerDisplay("{Name}: {DeclaredType}")]
public sealed record SqliteColumnInfo(
    string Name,
    string DeclaredType,
    SqliteAffinity Affinity,
    int Ordinal,
    int StorageOrdinal,
    int PrimaryKeyOrdinal,
    bool IsRowIdAlias,
    bool IsNotNull,
    string? DefaultSql);
