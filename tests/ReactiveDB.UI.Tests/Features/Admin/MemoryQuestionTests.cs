// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Features.Admin;
using ReactiveDB.UI.Tests.Views;

namespace ReactiveDB.UI.Tests.Features.Admin;

/// <summary>Checks the question before work that reads a whole database a second time.</summary>
public sealed class MemoryQuestionTests
{
    /// <summary>Name of the database.</summary>
    private const string Name = "large.dbrx";

    /// <summary>One gibibyte.</summary>
    private const long Gibibyte = 1L << 30;

    /// <summary>Memory that is far more than the database needs.</summary>
    private const long Plenty = 64 * Gibibyte;

    /// <summary>The question appears only when the memory is short, and it names both amounts.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task AsksOnlyWhenShort() => Interface.RunAsync(static async view =>
    {
        await Assert.That(await MemoryQuestion.AcceptsAsync(view.Shell, Name, Estimate(Plenty))).IsTrue();
        await Assert.That(await MemoryQuestion.AcceptsAsync(view.Shell, null)).IsTrue();
        var answer = MemoryQuestion.AcceptsAsync(view.Shell, Name, Estimate(Gibibyte));
        await Assert.That(answer.IsCompleted).IsFalse();
        await Interface.SubmitAsync(view.Shell.Dialogs, "Continue anyway");
        await Assert.That(await answer).IsTrue();
        await Assert.That(MemoryQuestion.Describe(Estimate(Gibibyte))).EndsWith("This computer has 1 GiB of free memory.");
    });

    /// <summary>A backup is checked unless reading it again could exhaust the memory. The form then says why.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CheckIsSuggestedWhileMemorySuffices()
    {
        await Assert.That(Backups.CheckOption(null) is { Default: true }).IsTrue();
        await Assert.That(Backups.CheckOption(Estimate(Plenty)) is { Default: true }).IsTrue();
        await Assert.That(Backups.CheckOption(Estimate(Plenty)).Help).DoesNotContain("free memory");
        await Assert.That(Backups.CheckOption(Estimate(Gibibyte)) is { Default: false }).IsTrue();
        await Assert.That(Backups.CheckOption(Estimate(Gibibyte)).Help).Contains("free memory");
    }

    /// <summary>Estimates a database that needs more than one gibibyte.</summary>
    /// <param name="available">Free memory.</param>
    /// <returns>The estimate.</returns>
    private static OpenEstimate Estimate(long available) => new(Gibibyte, 0, 0, available) { SteadyBytes = Gibibyte };
}
