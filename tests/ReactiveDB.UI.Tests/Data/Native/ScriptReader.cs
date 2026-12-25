// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Tests.Data.Native;

/// <summary>Runs scripts in the scope of an editor and joins the outcome of every statement.</summary>
internal static class ScriptReader
{
    /// <summary>Text between the outcomes of two statements.</summary>
    internal const string Separator = " / ";

    /// <summary>Runs a script.</summary>
    /// <param name="channel">Scope of an editor.</param>
    /// <param name="sql">Script.</param>
    /// <returns>Rows or the number of changed rows for each statement.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task<string> RunAsync(IQueryChannel channel, string sql) => RunAsync(channel, sql, ExecutionOptions.Everything);

    /// <summary>Runs a script with limits or parameters.</summary>
    /// <param name="channel">Scope of an editor.</param>
    /// <param name="sql">Script.</param>
    /// <param name="options">Limits and parameters.</param>
    /// <returns>Rows or the number of changed rows for each statement.</returns>
    internal static async Task<string> RunAsync(IQueryChannel channel, string sql, ExecutionOptions options)
    {
        var outcomes = new List<string>();
        await foreach (var result in channel.ExecuteAsync(sql, options, CancellationToken.None))
        {
            outcomes.Add(result.Rows is { } rows ? await SessionReader.TextAsync(rows.Rows) : $"affected {result.Affected}");
        }

        return string.Join(Separator, outcomes);
    }

    /// <summary>Runs a script and reads the last message.</summary>
    /// <param name="channel">Scope of an editor.</param>
    /// <param name="sql">Script.</param>
    /// <returns>The message, or null.</returns>
    internal static async Task<string?> MessageAsync(IQueryChannel channel, string sql)
    {
        string? message = null;
        await foreach (var result in channel.ExecuteAsync(sql, ExecutionOptions.Everything, CancellationToken.None))
        {
            message = result.Message;
        }

        return message;
    }
}
