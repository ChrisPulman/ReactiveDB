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
/// <param name="StorageOrdinal">Zero-based record position, or minus one for a virtual generated column.</param>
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
    string? DefaultSql)
{
    /// <summary>Gets the generated expression SQL, or null for an ordinary column.</summary>
    public string? GeneratedSql { get; init; }

    /// <summary>Gets whether a generated value is physically stored.</summary>
    public bool IsStored { get; init; }

    /// <summary>Gets whether the generated value is evaluated without a record slot.</summary>
    public bool IsVirtual => GeneratedSql is not null && !IsStored;

    /// <summary>Gets whether the effective source collation differs from BINARY.</summary>
    internal bool HasNonBinaryCollation => !Collation.Equals("BINARY", StringComparison.OrdinalIgnoreCase);

    /// <summary>Gets the effective declared column collation.</summary>
    internal string Collation { get; init; } = "BINARY";
}
