// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Admin;

/// <summary>What the backup tool of a server writes.</summary>
/// <param name="Database">Database.</param>
/// <param name="File">New file.</param>
/// <param name="HasRows">Whether rows are written, not only the structure.</param>
/// <param name="IsText">Whether the backup is an SQL script instead of the format of the tool.</param>
internal sealed record BackupRequest(string Database, string File, bool HasRows, bool IsText)
{
    /// <summary>Gets a value indicating whether the edition of a SQL Server can compress backups.</summary>
    internal bool IsCompressed { get; init; }
}
