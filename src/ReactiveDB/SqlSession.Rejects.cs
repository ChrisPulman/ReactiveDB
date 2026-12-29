// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Stored CSV rejects of one database handle.</summary>
internal sealed partial class SqlSession
{
    /// <summary>Recognizes the command that clears the reject tables.</summary>
    private static readonly Regex RejectStatement = new(
        @"\A\s*RESET\s+REJECTS\s*;?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Gets the rejects that queries of this handle stored.</summary>
    internal SqlRejectStore Rejects { get; private set; } = new(SqlRejectStore.DefaultRejects, SqlRejectStore.DefaultCharacters);

    /// <summary>Retains access to the handle's file import diagnostics.</summary>
    /// <param name="host">Session used by direct operations on the handle.</param>
    internal void InitializeFrom(SqlSession host)
    {
        _settings = host;
        Log = host.Log;
        _path = host.Path;
        Rejects = host.Rejects;
    }

    /// <summary>Clears the reject tables.</summary>
    /// <param name="sql">Complete statement.</param>
    /// <returns>Whether the statement was recognized.</returns>
    private bool TryResetRejects(string sql)
    {
        if (!RejectStatement.IsMatch(SqlComments.Normalize(sql)))
        {
            return false;
        }

        Rejects.Clear();
        return true;
    }
}
