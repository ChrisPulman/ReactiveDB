// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Ensures retry publication never replays failures raised by user callbacks.</summary>
public sealed class WriteRetryIsolationTests
{
    /// <summary>Maximum outer callback attempts if publication conflicts.</summary>
    private const int OuterAttempts = 3;

    /// <summary>Number of genuine nested publication conflicts before exhaustion.</summary>
    private const int InnerAttempts = 2;

    /// <summary>Maximum duration of a retry operation in these tests.</summary>
    private const int TimeoutSeconds = 10;

    /// <summary>An arbitrary callback exception escapes unchanged without replay or publication.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CallbackInvalidOperationIsNeverRetried()
    {
        var database = new Database();
        var expected = new InvalidOperationException("Transaction conflict. A newer catalog version has committed.");
        var calls = 0;
        var before = database.Current.Version;
        Exception? observed = null;
        try
        {
            _ = await database.WriteWithRetryAsync(
                (_, _, _) =>
                {
                    calls++;
                    throw expected;
                },
                new(OuterAttempts, TimeSpan.Zero, TimeSpan.FromSeconds(TimeoutSeconds)),
                CancellationToken.None);
        }
        catch (InvalidOperationException exception)
        {
            observed = exception;
        }

        await Assert.That(ReferenceEquals(observed, expected)).IsTrue();
        await Assert.That(calls).IsEqualTo(1);
        await Assert.That(database.Current.Version).IsEqualTo(before);
    }

    /// <summary>A genuine exhausted nested retry conflict is a callback failure to its outer retry.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestedExhaustedConflictIsNeverRetriedByOuterWrite()
    {
        var database = new Database();
        var nested = new Database();
        var outerCalls = 0;
        var innerCalls = 0;
        DatabaseWriteConflictException? expected = null;
        DatabaseWriteConflictException? observed = null;
        var before = database.Current.Version;
        try
        {
            _ = await database.WriteWithRetryAsync(
                async (_, _, token) =>
                {
                    outerCalls++;
                    try
                    {
                        _ = await nested.WriteWithRetryAsync(
                            async (_, _, innerToken) =>
                            {
                                innerCalls++;
                                _ = await nested.WriteAsync(static (_, _) => ValueTask.CompletedTask, innerToken);
                            },
                            new(InnerAttempts, TimeSpan.Zero, TimeSpan.FromSeconds(TimeoutSeconds)),
                            token);
                    }
                    catch (DatabaseWriteConflictException exception)
                    {
                        expected = exception;
                        throw;
                    }
                },
                new(OuterAttempts, TimeSpan.Zero, TimeSpan.FromSeconds(TimeoutSeconds)),
                CancellationToken.None);
        }
        catch (DatabaseWriteConflictException exception)
        {
            observed = exception;
        }

        await Assert.That(expected is not null).IsTrue();
        await Assert.That(ReferenceEquals(observed, expected)).IsTrue();
        await Assert.That(outerCalls).IsEqualTo(1);
        await Assert.That(innerCalls).IsEqualTo(InnerAttempts);
        await Assert.That(database.Current.Version).IsEqualTo(before);
    }
}
