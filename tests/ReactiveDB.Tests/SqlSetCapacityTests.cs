// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies key budgets across specialized set representations.</summary>
public sealed class SqlSetCapacityTests
{
    /// <summary>Only distinct rows consume slots, including rows with null lanes.</summary>
    /// <param name="width">Number of projected columns.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    public async Task DistinctAtCapacity(int width)
    {
        const int capacity = 2;
        using var scope = new SqlStatementLimits.Scope(new() { BufferRows = capacity });
        var lanes = new SqlIntegerSetLanes(width);
        await Assert.That(lanes.Accept()).IsTrue();
        lanes.SetDouble(0, true, BitConverter.DoubleToInt64Bits(1));
        await Assert.That(lanes.Accept()).IsTrue();
        await Assert.That(lanes.Accept()).IsFalse();
        lanes.SetDouble(0, false, 0);
        await Assert.That(lanes.Accept()).IsFalse();
        lanes.SetDouble(0, true, BitConverter.DoubleToInt64Bits(0));
        await Assert.That(() => lanes.Accept()).Throws<InvalidOperationException>();
    }

    /// <summary>Repeated build keys preserve multiplicity without consuming extra key slots.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MultisetAtCapacity()
    {
        using var scope = new SqlStatementLimits.Scope(new() { BufferRows = 1 });
        var index = new IntegerSetIndex(IntegerSetOperation.IntersectAll);
        index.AddRight([1, 0]);
        index.AddRight([1, 0]);
        await Assert.That(() => index.AddRight([0, 1])).Throws<InvalidOperationException>();
        await Assert.That(index.Accept([1, 0])).IsTrue();
        await Assert.That(index.Accept([1, 0])).IsTrue();
        await Assert.That(index.Accept([1, 0])).IsFalse();
    }
}
