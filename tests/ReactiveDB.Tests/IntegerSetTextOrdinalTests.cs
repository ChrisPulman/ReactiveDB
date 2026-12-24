// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ordinal equality for single-lane text set keys.</summary>
public sealed class IntegerSetTextOrdinalTests
{
    /// <summary>Null and empty text are distinct keys, and each is deduplicated.</summary>
    /// <returns>The test completion task.</returns>
    [Test]
    public async Task NullAndEmptyAreDistinct()
    {
        var lanes = new SqlIntegerSetLanes(1);
        lanes.SetText(0, null);
        await Assert.That(lanes.Accept()).IsTrue();
        lanes.SetText(0, string.Empty);
        await Assert.That(lanes.Accept()).IsTrue();
        lanes.SetText(0, null);
        await Assert.That(lanes.Accept()).IsFalse();
        lanes.SetText(0, string.Empty);
        await Assert.That(lanes.Accept()).IsFalse();
    }

    /// <summary>Canonically equivalent Unicode sequences remain separate ordinal keys.</summary>
    /// <returns>The test completion task.</returns>
    [Test]
    public async Task UnicodeNormalizationDoesNotMergeKeys()
    {
        var lanes = new SqlIntegerSetLanes(1);
        lanes.SetText(0, "\u00e9");
        await Assert.That(lanes.Accept()).IsTrue();
        lanes.SetText(0, "e\u0301");
        await Assert.That(lanes.Accept()).IsTrue();
        lanes.SetText(0, "\u00e9");
        await Assert.That(lanes.Accept()).IsFalse();
        lanes.SetText(0, "e\u0301");
        await Assert.That(lanes.Accept()).IsFalse();
    }

    /// <summary>Text keys are case-sensitive.</summary>
    /// <returns>The test completion task.</returns>
    [Test]
    public async Task CaseDifferencesRemainDistinct()
    {
        var lanes = new SqlIntegerSetLanes(1);
        lanes.SetText(0, "value");
        await Assert.That(lanes.Accept()).IsTrue();
        lanes.SetText(0, "Value");
        await Assert.That(lanes.Accept()).IsTrue();
        lanes.SetText(0, "value");
        await Assert.That(lanes.Accept()).IsFalse();
        lanes.SetText(0, "Value");
        await Assert.That(lanes.Accept()).IsFalse();
    }

    /// <summary>Equal text is deduplicated even when held by different string instances.</summary>
    /// <returns>The test completion task.</returns>
    [Test]
    public async Task EqualStringsFromSeparateInstancesAreDuplicates()
    {
        var first = new string(['o', 'r', 'd', 'i', 'n', 'a', 'l']);
        var second = new string(['o', 'r', 'd', 'i', 'n', 'a', 'l']);
        await Assert.That(ReferenceEquals(first, second)).IsFalse();

        var lanes = new SqlIntegerSetLanes(1);
        lanes.SetText(0, first);
        await Assert.That(lanes.Accept()).IsTrue();
        lanes.SetText(0, second);
        await Assert.That(lanes.Accept()).IsFalse();
    }

    /// <summary>Embedded null characters and the characters after them participate in equality.</summary>
    /// <returns>The test completion task.</returns>
    [Test]
    public async Task EmbeddedNullCharactersParticipateInEquality()
    {
        var lanes = new SqlIntegerSetLanes(1);
        lanes.SetText(0, "a");
        await Assert.That(lanes.Accept()).IsTrue();
        lanes.SetText(0, "a\0b");
        await Assert.That(lanes.Accept()).IsTrue();
        lanes.SetText(0, "a\0c");
        await Assert.That(lanes.Accept()).IsTrue();
        lanes.SetText(0, "a\0b");
        await Assert.That(lanes.Accept()).IsFalse();
        lanes.SetText(0, "a");
        await Assert.That(lanes.Accept()).IsFalse();
        lanes.SetText(0, "a\0c");
        await Assert.That(lanes.Accept()).IsFalse();
    }
}
