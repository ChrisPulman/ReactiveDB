// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks invocation-local argument storage in shared application registrations.</summary>
public sealed class ApplicationScalarConcurrencyTests
{
    /// <summary>Concurrent independent query invocations.</summary>
    private const int QueryCount = 16;

    /// <summary>Rows evaluated by each query.</summary>
    private const int RowCount = 101;

    /// <summary>Distance between independent query input ranges.</summary>
    private const int QueryStride = 1000;

    /// <summary>Callback work that permits competing invocations to overlap.</summary>
    private const int SpinIterations = 1000;

    /// <summary>Inline and wider spans retain their own row's values throughout concurrent callbacks.</summary>
    /// <param name="arity">Number of arguments in the shared registration.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(2)]
    [Arguments(12)]
    [Arguments(24)]
    public async Task SharedRegistrationKeepsConcurrentArgumentsIsolated(int arity)
    {
        var argumentTypes = new Type[arity];
        Array.Fill(argumentTypes, typeof(int));
        var function = ApplicationScalarFunction.Create(
            "app_sequence",
            argumentTypes,
            typeof(int),
            (values, _) =>
            {
                var first = (int)values[0]!;
                Thread.SpinWait(SpinIterations);
                if (values.Length != arity)
                {
                    throw new InvalidOperationException("Unexpected argument count.");
                }

                for (var index = 0; index < values.Length; index++)
                {
                    if (values[index] is not int actual || actual != first + index)
                    {
                        throw new InvalidOperationException("Concurrent argument storage was overwritten.");
                    }
                }

                return first;
            });
        var extension = new ApplicationScalarExtension("concurrency", "1.0.0", [function]);
        var database = new Database([extension]);
        _ = await database.ExecuteSqlAsync("LOAD concurrency", CancellationToken.None);
        var snapshot = database.Current;
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var queries = new Task[QueryCount];
        for (var query = 0; query < QueryCount; query++)
        {
            var first = query * QueryStride;
            queries[query] = Task.Run(async () =>
            {
                await start.Task;
                var argumentSql = new string[arity];
                for (var index = 0; index < arity; index++)
                {
                    argumentSql[index] = $"CAST(i + {first + index} AS INTEGER)";
                }

                var arguments = string.Join(", ", argumentSql);
                var rows = await snapshot.QuerySql($"SELECT app_sequence({arguments}) AS value FROM range({RowCount}) t(i) ORDER BY i", CancellationToken.None).ToArrayAsync();
                await Assert.That(rows.Length).IsEqualTo(RowCount);
                for (var index = 0; index < rows.Length; index++)
                {
                    await Assert.That(rows[index]["value"]).IsEqualTo(first + index);
                }
            });
        }

        start.SetResult();
        await Task.WhenAll(queries);
    }
}
