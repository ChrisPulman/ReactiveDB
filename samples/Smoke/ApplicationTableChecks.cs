// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB;

namespace Smoke;

/// <summary>Exercises application table delegates through public SQL in the Native AOT consumer.</summary>
internal static class ApplicationTableChecks
{
    /// <summary>Identifier of the first retained reading.</summary>
    private const int FirstMatch = 2;

    /// <summary>Identifier of the match in the second batch.</summary>
    private const int SecondMatch = 4;

    /// <summary>Expected number of matching readings.</summary>
    private const int MatchCount = 2;

    /// <summary>Checks literal arguments, multiple batches and the engine's residual filter.</summary>
    /// <returns>Completion of consumer verification.</returns>
    /// <exception cref="InvalidOperationException">The application table result is incorrect.</exception>
    internal static async Task VerifyAsync()
    {
        var function = new ApplicationTableFunction(
            "app_readings",
            [typeof(int), typeof(string)],
            [new("id", typeof(int)), new("value", typeof(int))],
            ReadAsync);
        var extension = new ApplicationTableExtension("sensors", "1.0.0", [function]);
        var database = new Database([], [extension]);
        _ = await database.ExecuteSqlAsync("LOAD sensors", CancellationToken.None).ConfigureAwait(false);
        var rows = await database.Current.QuerySql(
            "SELECT id FROM app_readings(1, 'north') WHERE id >= 2 AND value < 10",
            CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        if (rows.Length != MatchCount || rows[0].Count != 1 || rows[1].Count != 1
            || rows[0]["id"] is not FirstMatch || rows[1]["id"] is not SecondMatch)
        {
            throw new InvalidOperationException("Application table SQL smoke failed.");
        }
    }

    /// <summary>Returns complete schema-width rows and leaves advisory filters to the engine.</summary>
    /// <param name="scan">Literal arguments and optional pushdown hints.</param>
    /// <param name="cancellationToken">Consumer cancellation.</param>
    /// <returns>Two independent batches of readings.</returns>
    /// <exception cref="InvalidOperationException">Literal arguments were not preserved.</exception>
    /// <exception cref="OperationCanceledException">The consumer canceled the scan.</exception>
    private static async IAsyncEnumerable<IReadOnlyList<object?[]>> ReadAsync(
        ApplicationTableScan scan,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        const int source = 1;
        const int excludedValue = 15;
        const int firstValue = 5;
        const int secondValue = 7;
        const int excludedId = 3;
        const int argumentCount = 2;
        if (scan.Arguments.Count != argumentCount || scan.Arguments[0] is not source || scan.Arguments[1] is not "north")
        {
            throw new InvalidOperationException("Application table arguments were not preserved.");
        }

        await Task.CompletedTask.ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        yield return new object?[][] { [source, firstValue], [FirstMatch, firstValue] };
        cancellationToken.ThrowIfCancellationRequested();
        yield return new object?[][] { [excludedId, excludedValue], [SecondMatch, secondValue] };
    }
}
