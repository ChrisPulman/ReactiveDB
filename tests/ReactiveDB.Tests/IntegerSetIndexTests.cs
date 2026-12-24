// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ownership and multiplicities of wide integer set keys.</summary>
public sealed class IntegerSetIndexTests
{
    /// <summary>First component of the test key.</summary>
    private const long FirstValue = 17;

    /// <summary>Second component of the test key.</summary>
    private const long SecondValue = 29;

    /// <summary>Replacement component used when reusing a scratch key.</summary>
    private const long ReplacementValue = 41;

    /// <summary>Number of entries for one distinct key.</summary>
    private const int OneEntry = 1;

    /// <summary>Multiplicity after adding the same key twice.</summary>
    private const long DuplicateCount = 2;

    /// <summary>Right-side keys remain stable after the caller reuses its scratch array.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AddRightOwnsScratchKey()
    {
        var index = new IntegerSetIndex(IntegerSetOperation.Intersect);
        long[] scratch = [FirstValue, SecondValue];
        index.AddRight(scratch);
        scratch[0] = ReplacementValue;

        await Assert.That(index.Accept([FirstValue, SecondValue])).IsTrue();
        await Assert.That(index.Accept(scratch)).IsFalse();
    }

    /// <summary>Keys retained while scanning a union are independent of the scratch array.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AcceptOwnsScratchKey()
    {
        var index = new IntegerSetIndex(IntegerSetOperation.Union);
        long[] scratch = [FirstValue, SecondValue];
        await Assert.That(index.Accept(scratch)).IsTrue();
        scratch[0] = ReplacementValue;

        await Assert.That(index.Accept([FirstValue, SecondValue])).IsFalse();
        await Assert.That(index.Accept(scratch)).IsTrue();
        await Assert.That(index.Accept([ReplacementValue, SecondValue])).IsFalse();
    }

    /// <summary>Repeated right-side keys share an entry and retain the appropriate count.</summary>
    /// <param name="operation">Intersection or difference semantics.</param>
    /// <param name="expectedCount">Expected stored multiplicity.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(IntegerSetOperation.Intersect, 1L)]
    [Arguments(IntegerSetOperation.Except, 1L)]
    [Arguments(IntegerSetOperation.IntersectAll, DuplicateCount)]
    [Arguments(IntegerSetOperation.ExceptAll, DuplicateCount)]
    public async Task DuplicateRightKeysShareAnEntry(IntegerSetOperation operation, long expectedCount)
    {
        var index = new IntegerSetIndex(operation);
        index.AddRight([FirstValue, SecondValue]);
        index.AddRight([FirstValue, SecondValue]);

        await Assert.That(index.Counts.Count).IsEqualTo(OneEntry);
        await Assert.That(index.Counts[[FirstValue, SecondValue]]).IsEqualTo(expectedCount);
    }

    /// <summary>Incrementing an exhausted count throws without changing the retained count.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IntersectAllCountOverflowThrows()
    {
        var index = new IntegerSetIndex(IntegerSetOperation.IntersectAll);
        long[] key = [FirstValue, SecondValue];
        index.AddRight(key);
        index.Counts[key] = long.MaxValue;

        await Assert.That(() => index.AddRight(key)).Throws<OverflowException>();
        await Assert.That(index.Counts.Count).IsEqualTo(OneEntry);
        await Assert.That(index.Counts[key]).IsEqualTo(long.MaxValue);
    }
}
