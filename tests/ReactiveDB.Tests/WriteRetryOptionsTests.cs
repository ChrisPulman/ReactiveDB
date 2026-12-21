// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks retry option constructor bounds and retained values.</summary>
public sealed class WriteRetryOptionsTests
{
    /// <summary>Largest accepted attempt count.</summary>
    private const int MaximumAttempts = 1024;

    /// <summary>Largest accepted delay and timeout.</summary>
    private static readonly TimeSpan OneDay = TimeSpan.FromDays(1);

    /// <summary>Smallest accepted positive timeout.</summary>
    private static readonly TimeSpan OneTick = TimeSpan.FromTicks(1);

    /// <summary>Accepts both endpoints and preserves all constructor values.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ValidBoundaries()
    {
        var lower = new DatabaseWriteRetryOptions(1, TimeSpan.Zero, OneTick);
        await Assert.That(lower.MaximumAttempts).IsEqualTo(1);
        await Assert.That(lower.Delay).IsEqualTo(TimeSpan.Zero);
        await Assert.That(lower.Timeout).IsEqualTo(OneTick);
        var upper = new DatabaseWriteRetryOptions(MaximumAttempts, OneDay, OneDay);
        await Assert.That(upper.MaximumAttempts).IsEqualTo(MaximumAttempts);
        await Assert.That(upper.Delay).IsEqualTo(OneDay);
        await Assert.That(upper.Timeout).IsEqualTo(OneDay);
    }

    /// <summary>Rejects attempt counts below one or above the maximum.</summary>
    /// <param name="attempts">Invalid attempt count.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(int.MinValue)]
    [Arguments(0)]
    [Arguments(MaximumAttempts + 1)]
    [Arguments(int.MaxValue)]
    public async Task InvalidAttempts(int attempts) =>
        await Assert.That(() => new DatabaseWriteRetryOptions(attempts, TimeSpan.Zero, OneTick)).Throws<ArgumentOutOfRangeException>();

    /// <summary>Rejects negative delays and delays longer than a day.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task InvalidDelays()
    {
        TimeSpan[] invalid = [TimeSpan.MinValue, -OneTick, OneDay + OneTick, TimeSpan.MaxValue];
        foreach (var delay in invalid)
        {
            await Assert.That(() => new DatabaseWriteRetryOptions(1, delay, OneTick)).Throws<ArgumentOutOfRangeException>();
        }
    }

    /// <summary>Rejects nonpositive timeouts and timeouts longer than a day.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task InvalidTimeouts()
    {
        TimeSpan[] invalid = [TimeSpan.MinValue, -OneTick, TimeSpan.Zero, OneDay + OneTick, TimeSpan.MaxValue];
        foreach (var timeout in invalid)
        {
            await Assert.That(() => new DatabaseWriteRetryOptions(1, TimeSpan.Zero, timeout)).Throws<ArgumentOutOfRangeException>();
        }
    }
}
