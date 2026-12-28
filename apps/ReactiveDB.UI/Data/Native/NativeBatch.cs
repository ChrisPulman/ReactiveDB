// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB.UI.Data.Native;

/// <summary>Runs a transaction with savepoints as one unit on the connection of an editor, which holds its temporary tables.</summary>
internal static partial class NativeBatch
{
    /// <summary>Runs the statements from BEGIN to the end of the transaction. A failure undoes all of them.</summary>
    /// <param name="connection">Editor connection without an open transaction.</param>
    /// <param name="statements">Whole transaction.</param>
    /// <param name="cancellationToken">Undoes the transaction.</param>
    /// <returns>The number of rows changed by the statements that were kept.</returns>
    internal static async ValueTask<long> RunAsync(DatabaseConnection connection, IReadOnlyList<string> statements, CancellationToken cancellationToken)
    {
        var points = new List<(string Name, long Affected)>();
        var affected = 0L;
        try
        {
            foreach (var statement in statements)
            {
                affected += await connection.ExecuteSqlAsync(statement, cancellationToken).ConfigureAwait(false);
                if (NativeStatement.Route(statement) is NativeRoute.Savepoint)
                {
                    affected = Follow(points, SavepointSyntax().Match(NativeStatement.WithoutComments(statement)), affected);
                }
            }

            return NativeStatement.Route(statements[^1]) is NativeRoute.Rollback ? 0 : affected;
        }
        catch
        {
            if (connection.InTransaction)
            {
                _ = await connection.ExecuteSqlAsync("ROLLBACK", CancellationToken.None).ConfigureAwait(false);
            }

            throw;
        }
    }

    /// <summary>Matches a savepoint statement that the database has accepted.</summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(
        """\A(?<verb>\w+)(?:\s+TO)?(?:\s+SAVEPOINT)?\s+(?<name>\w+|"(?:[^"]|"")+")\s*;?\s*\z""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SavepointSyntax();

    /// <summary>Keeps the count of changed rows in step with the savepoints.</summary>
    /// <param name="points">Open savepoints, newest last.</param>
    /// <param name="match">Savepoint statement.</param>
    /// <param name="affected">Rows changed so far.</param>
    /// <returns>Rows that are still changed.</returns>
    private static long Follow(List<(string Name, long Affected)> points, Match match, long affected)
    {
        var verb = match.Groups["verb"].Value;
        var name = match.Groups["name"].Value;
        name = name.StartsWith('"') ? name[1..^1].Replace("\"\"", "\"", StringComparison.Ordinal) : name;
        if (verb.Equals("SAVEPOINT", StringComparison.OrdinalIgnoreCase))
        {
            points.Add((name, affected));
            return affected;
        }

        var index = points.FindLastIndex(point => point.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (verb.Equals("RELEASE", StringComparison.OrdinalIgnoreCase))
        {
            points.RemoveRange(index, points.Count - index);
            return affected;
        }

        points.RemoveRange(index + 1, points.Count - index - 1);
        return points[index].Affected;
    }
}
