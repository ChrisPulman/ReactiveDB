// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts;

/// <summary>Recognizes and protects queries that run without a question, such as the queries of a dashboard file from another person.</summary>
internal static class SafeQuery
{
    /// <summary>Statement after which a server refuses every change, also inside functions.</summary>
    private const string Protection = "START TRANSACTION READ ONLY";

    /// <summary>Determines whether a script is one query whose text changes nothing.</summary>
    /// <param name="session">Source, or null when it is not open.</param>
    /// <param name="sql">Script.</param>
    /// <returns><see langword="false"/> for several statements, and for queries that delete, store or number rows on the way.</returns>
    internal static bool Applies(IDataSession? session, string sql) =>
        SqlScript.IsReadOnly(sql) && SqlScript.Split(sql).Count == 1 && (session is not ProviderSession server || ProviderScript.Split(server.Provider, sql) is [{ IsQuery: true }]);

    /// <summary>Returns the statement without the semicolon and the comments behind it, so that it can be a part of another one.</summary>
    /// <param name="sql">One statement.</param>
    /// <returns>The statement.</returns>
    internal static string Statement(string sql) => SqlScript.Split(sql) is [var statement] ? statement : sql.Trim();

    /// <summary>Lets a server refuse every change on a connection until it is closed. A function can hide a change.</summary>
    /// <param name="session">Source.</param>
    /// <param name="channel">New connection.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>A task that completes when the connection is protected. Other sources have no such protection.</returns>
    internal static async Task ProtectAsync(IDataSession session, IQueryChannel channel, CancellationToken cancellationToken)
    {
        if (session is not ProviderSession server || (server.Provider != ProviderDialect.PostgreSql && server.Provider != ProviderDialect.MySql))
        {
            return;
        }

        await foreach (var result in channel.ExecuteAsync(Protection, ExecutionOptions.Everything, cancellationToken).ConfigureAwait(false))
        {
            // The statement returns nothing.
            _ = result;
        }
    }
}
