// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Tests.Data;

/// <summary>Exercises checkpoint calls through an editor channel.</summary>
public sealed class NativeCheckpointCallTests
{
    /// <summary>Checkpoint calls accept an optional database name and reject invalid calls.</summary>
    /// <param name="name">Procedure name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("checkpoint")]
    [Arguments("force_checkpoint")]
    public async Task CallsUseMaintenanceRoute(string name)
    {
        await using var session = SourceFactory.CreateMemory(1);
        await using var channel = session.OpenChannel();
        await RunAsync(channel, $"CALL {name}()");
        await RunAsync(channel, $"CALL {name}('reactivedb')");
        await Assert.That(async () => await RunAsync(channel, $"CALL {name}('missing')")).Throws<InvalidOperationException>();
        await Assert.That(async () => await RunAsync(channel, $"CALL {name}(1)")).Throws<FormatException>();
        await RunAsync(channel, "BEGIN");
        await Assert.That(async () => await RunAsync(channel, $"CALL {name}()")).Throws<InvalidOperationException>();
        await Assert.That(channel.InTransaction).IsTrue();
        await RunAsync(channel, "ROLLBACK");
    }

    /// <summary>Runs a statement and consumes the result.</summary>
    /// <param name="channel">Editor channel.</param>
    /// <param name="sql">Statement.</param>
    /// <returns>Completion.</returns>
    private static async Task RunAsync(IQueryChannel channel, string sql)
    {
        await foreach (var result in channel.ExecuteAsync(sql, new(0), CancellationToken.None))
        {
            if (result.Rows is { } rows)
            {
                _ = await rows.Rows.CountAsync();
            }
        }
    }
}
