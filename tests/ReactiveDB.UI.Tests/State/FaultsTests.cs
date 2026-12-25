// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Tests.State;

/// <summary>Checks what happens to exceptions that nothing else caught.</summary>
public sealed class FaultsTests
{
    /// <summary>The message has the reason first and the text for a report after it, and the application continues.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReportsAndContinues()
    {
        using var work = new WorkTracker();
        await Assert.That(new Faults(work, new ManualTime()).Report(new InvalidOperationException("The wheel is stuck."))).IsTrue();
        await Assert.That(work.Latest.Value.IsError).IsTrue();
        await Assert.That(work.Latest.Value.Text).StartsWith("This did not work: The wheel is stuck.");
        await Assert.That(work.Latest.Value.Text).Contains(nameof(InvalidOperationException));
    }

    /// <summary>The application ends when the same thing fails all the time, but not when failures are rare.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EndsWhenEverythingFails()
    {
        using var work = new WorkTracker();
        var clock = new ManualTime();
        var faults = new Faults(work, clock);
        for (var count = 0; count < Faults.Limit; count++)
        {
            await Assert.That(faults.Report(new InvalidOperationException())).IsTrue();
        }

        await Assert.That(faults.Report(new InvalidOperationException())).IsFalse();
        clock.Advance((int)Faults.Span.TotalSeconds + 1);
        await Assert.That(faults.Report(new InvalidOperationException())).IsTrue();
    }
}
