// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Checks requests that arrive while the answer of a command is being written.</summary>
public sealed class DatabaseLinkAnswerTests
{
    /// <summary>Deadline for transport tests.</summary>
    private const int TimeoutSeconds = TestHangGuard.Seconds;

    /// <summary>The identifier stays in use until its answer is written. A client that already has the answer can use it at once.</summary>
    /// <param name="kindCode">Second request with the same identifier.</param>
    /// <param name="answerCode">Answer to the second request.</param>
    /// <param name="isDelivered">Whether the client has the first answer before its write returns.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments((byte)DatabaseLinkKind.Execute, (byte)DatabaseLinkKind.Result, false)]
    [Arguments((byte)DatabaseLinkKind.Execute, (byte)DatabaseLinkKind.Result, true)]
    [Arguments((byte)DatabaseLinkKind.Subscribe, (byte)DatabaseLinkKind.Snapshot, false)]
    [Arguments((byte)DatabaseLinkKind.Subscribe, (byte)DatabaseLinkKind.Snapshot, true)]
    [Arguments((byte)DatabaseLinkKind.Unsubscribe, (byte)DatabaseLinkKind.Completed, false)]
    [Arguments((byte)DatabaseLinkKind.Unsubscribe, (byte)DatabaseLinkKind.Completed, true)]
    public async Task IdentifierIsInUseUntilAnswerIsWritten(byte kindCode, byte answerCode, bool isDelivered)
    {
        const int id = 7;
        var kind = (DatabaseLinkKind)kindCode;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        await using var stream = new SteppedLinkStream();
        var serving = await ServeAsync(stream, deadline.Token);
        stream.Hold(isDelivered);
        await stream.DeliverAsync(DatabaseLinkKind.Execute, id, "first");
        await stream.Holding.WaitAsync(deadline.Token);
        if (isDelivered)
        {
            await VerifyAnswerAsync(stream, DatabaseLinkKind.Result, id, deadline.Token);
        }

        await stream.DeliverAsync(kind, id, kind == DatabaseLinkKind.Unsubscribe ? string.Empty : "second");

        // The session has not accepted the request, and has not ended because of it.
        await Assert.That(stream.IsReading).IsFalse();
        await Assert.That(serving.IsCompleted).IsFalse();
        stream.Release();
        if (!isDelivered)
        {
            await VerifyAnswerAsync(stream, DatabaseLinkKind.Result, id, deadline.Token);
        }

        await VerifyAnswerAsync(stream, (DatabaseLinkKind)answerCode, id, deadline.Token);
        await deadline.CancelAsync();
        await Assert.That(async () => await serving).Throws<OperationCanceledException>();
    }

    /// <summary>A client that has an answer can send the next command at once, also when all other places are taken.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DeliveredAnswerFreesItsPlace()
    {
        const int maximumOperations = 1024;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        await using var stream = new SteppedLinkStream();
        var serving = await ServeAsync(stream, deadline.Token);
        stream.Hold(true);
        await stream.DeliverAsync(DatabaseLinkKind.Execute, 1, "first");
        await stream.Holding.WaitAsync(deadline.Token);
        await VerifyAnswerAsync(stream, DatabaseLinkKind.Result, 1, deadline.Token);
        for (var id = 2; id <= maximumOperations + 1; id++)
        {
            await stream.DeliverAsync(DatabaseLinkKind.Execute, id, "next");
        }

        stream.Release();
        for (var id = 2; id <= maximumOperations + 1; id++)
        {
            await VerifyAnswerAsync(stream, DatabaseLinkKind.Result, id, deadline.Token);
        }

        await deadline.CancelAsync();
        await Assert.That(async () => await serving).Throws<OperationCanceledException>();
    }

    /// <summary>Starts a session that allows everything, and receives its acknowledgement.</summary>
    /// <param name="stream">Transport.</param>
    /// <param name="token">Test deadline.</param>
    /// <returns>Session completion.</returns>
    private static async Task<Task> ServeAsync(SteppedLinkStream stream, CancellationToken token)
    {
        var serving = DatabaseLinkSession.ServeAsync(
            stream,
            static (_, _, _) => ValueTask.FromResult(true),
            static (_, _) => Task.FromResult("ok"u8.ToArray()),
            static (_, cancellation) => HoldSnapshot(cancellation),
            token);
        _ = await DatabaseLinkFrame.ReadAsync(stream.Answers, DatabaseLinkFrame.MaximumLength, token);
        return serving;
    }

    /// <summary>Reads one answer.</summary>
    /// <param name="stream">Transport.</param>
    /// <param name="kind">Expected kind.</param>
    /// <param name="id">Expected identifier.</param>
    /// <param name="token">Test deadline.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyAnswerAsync(SteppedLinkStream stream, DatabaseLinkKind kind, int id, CancellationToken token)
    {
        var answer = await DatabaseLinkWire.ReadAsync(stream.Answers, false, token);
        await Assert.That(answer.Kind).IsEqualTo(kind);
        await Assert.That(answer.Id).IsEqualTo(id);
    }

    /// <summary>Produces one snapshot and stays active.</summary>
    /// <param name="token">Worker cancellation.</param>
    /// <returns>One snapshot.</returns>
    private static async IAsyncEnumerable<DatabaseLinkUpdate> HoldSnapshot([EnumeratorCancellation] CancellationToken token)
    {
        yield return new(1, "[]"u8.ToArray());
        await Task.Delay(Timeout.InfiniteTimeSpan, token);
    }
}
