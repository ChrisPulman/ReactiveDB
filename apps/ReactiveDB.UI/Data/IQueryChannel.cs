// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data;

/// <summary>The private execution scope of one editor: its connection, current schema and open transaction.</summary>
internal interface IQueryChannel : IAsyncDisposable
{
    /// <summary>Gets a value indicating whether a transaction started by the user is still open.</summary>
    bool InTransaction { get; }

    /// <summary>Gets the database that a script selected instead of the one of the source, or null. The explorer does not follow this choice.</summary>
    string? OtherDatabase => null;

    /// <summary>Runs a script and returns each outcome in order. Rows must be read before the next outcome is requested.</summary>
    /// <param name="sql">Script in the dialect of the source.</param>
    /// <param name="options">Limits and parameters.</param>
    /// <param name="cancellationToken">Stops execution and row reads.</param>
    /// <returns>One outcome for each statement that reports one.</returns>
    IAsyncEnumerable<StatementResult> ExecuteAsync(string sql, ExecutionOptions options, CancellationToken cancellationToken);
}
