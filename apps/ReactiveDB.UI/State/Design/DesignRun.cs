// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Carries out schema changes.</summary>
internal static class DesignRun
{
    /// <summary>Runs steps as one script on one connection. After a failure, the connection is made usable again before the error is passed on.</summary>
    /// <param name="session">Source.</param>
    /// <param name="steps">Ordered steps.</param>
    /// <param name="progress">Receives the step that runs.</param>
    /// <param name="cancellationToken">Stops the script.</param>
    /// <returns>Completion of the script.</returns>
    internal static async Task RunAsync(IDataSession session, IReadOnlyList<DesignStep> steps, IProgress<WorkProgress>? progress, CancellationToken cancellationToken)
    {
        if (steps.Count == 0)
        {
            return;
        }

        var channel = session.OpenChannel();
        await using var owned = channel.ConfigureAwait(false);
        try
        {
            // Servers can keep the first results until later ones are there, so only a single step is known to run.
            progress?.Report(new(steps.Count == 1 ? steps[0].Summary : $"Running {steps.Count:N0} steps", 0));
            var done = 0;
            await foreach (var result in channel.ExecuteAsync(session.Dialect.Script(steps), ExecutionOptions.Everything, cancellationToken).ConfigureAwait(false))
            {
                // A step can have several statements, so the next one starts with the statement that ends the step.
                if (done < steps.Count && steps[done].Sql.TrimEnd().EndsWith(result.Sql.Trim().TrimEnd(';'), StringComparison.Ordinal))
                {
                    done++;
                }

                progress?.Report(new(done < steps.Count ? steps[done].Summary : "Finishing", (double)done / steps.Count));
            }
        }
        catch
        {
            await RecoverAsync(channel, session.Dialect.Recovery).ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Runs the statements that restore a connection. Each one is tried, because some of them fail when there is nothing to restore.</summary>
    /// <param name="channel">Connection.</param>
    /// <param name="statements">Statements.</param>
    /// <returns>Completion of the statements.</returns>
    private static async Task RecoverAsync(IQueryChannel channel, IReadOnlyList<string> statements)
    {
        foreach (var statement in statements)
        {
            try
            {
                await foreach (var result in channel.ExecuteAsync(statement, ExecutionOptions.Everything, CancellationToken.None).ConfigureAwait(false))
                {
                    _ = result;
                }
            }
            catch (Exception error) when (error is DbException or InvalidOperationException)
            {
                // The script failed before the state that this statement undoes.
                continue;
            }
        }
    }
}
