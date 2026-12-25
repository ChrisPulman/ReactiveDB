// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Tests.Data;

/// <summary>Tests that memory used by other programs is not offered to this one.</summary>
public sealed class FreeMemoryTests
{
    /// <summary>What the system reports counts first. The runtime knows nothing before its first collection.</summary>
    /// <param name="free">Free memory of the computer.</param>
    /// <param name="limit">Memory of the computer or limit of the program.</param>
    /// <param name="used">Memory used by all programs.</param>
    /// <param name="own">Memory used by this program.</param>
    /// <param name="expected">Memory that can be used.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(6, 0, 0, 2, 6)]
    [Arguments(6, 16, 1, 2, 6)]
    [Arguments(6, 4, 1, 2, 2)]
    [Arguments(0, 16, 10, 2, 6)]
    [Arguments(0, 16, 20, 2, 1)]
    [Arguments(0, 0, 0, 2, 0)]
    public async Task CombinesMeasurements(long free, long limit, long used, long own, long expected) =>
        await Assert.That(FreeMemory.Combine(free, limit, used, own)).IsEqualTo(expected);

    /// <summary>A database that needs more than the free memory is risky, whatever the size of the computer.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MeasuresThisComputer()
    {
        var available = OpenEstimate.For("missing.dbrx").AvailableBytes;
        await Assert.That(available).IsGreaterThan(OperatingSystem.IsMacOS() ? -1 : 0);
        var limit = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
        await Assert.That(limit == 0 || available < limit).IsTrue();
    }
}
