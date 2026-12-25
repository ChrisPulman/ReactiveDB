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

    /// <summary>A failed task that nobody waited for is reported when it belongs to the application. A stopped one, and one of a library, are not.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReportsIgnoredTasks()
    {
        using var work = new WorkTracker();
        var faults = new Faults(work, new ManualTime());
        faults.ReportIgnored(new InvalidOperationException("Somebody else"));
        faults.ReportIgnored(Thrown(new OperationCanceledException()));
        await Assert.That(work.Latest.Value.Text).IsEmpty();
        var error = Thrown(new InvalidOperationException("The wheel is stuck."));
        faults.ReportIgnored(error);
        await Assert.That(work.Latest.Value.Text).StartsWith("This did not work: The wheel is stuck.");
        work.Report(string.Empty);
        faults.ReportIgnored(error);
        await Assert.That(work.Latest.Value.Text).IsEmpty().Because("the message was dismissed");
    }

    /// <summary>Gives an exception the place where it was thrown.</summary>
    /// <param name="error">Exception.</param>
    /// <returns>The same exception.</returns>
    private static Exception Thrown(Exception error)
    {
        try
        {
            throw error;
        }
        catch (Exception thrown) when (thrown == error)
        {
            return thrown;
        }
    }
}
