// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Connection-local prepared statement catalog.</summary>
internal sealed partial class SqlInformation
{
    /// <summary>Known statement definition fields.</summary>
    private static readonly SqlMetadata PreparedStatementsMetadata = new("name statement parameter_count parameter_types result_types");

    /// <summary>Reads independent metadata rows from the owning connection.</summary>
    /// <param name="session">Owning connection session.</param>
    /// <param name="token">Cancellation during snapshot construction.</param>
    /// <returns>Prepared statement definitions.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static object?[][] PreparedStatementsRows(SqlSession session, CancellationToken token) => session.PreparedMetadata(token);
}
