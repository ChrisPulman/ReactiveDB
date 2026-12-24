// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks selected writer union branches resolve to reader branch order and first compatible type.</summary>
public sealed class AvroUnionResolutionTests
{
    /// <summary>General writer union.</summary>
    private const string Writer = "[\"int\",\"string\",\"boolean\"]";

    /// <summary>Fixture integer value.</summary>
    private const int Value = 7;

    /// <summary>Reordered reader unions expose the reader branch index instead of the writer index.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReorderedReaderRetagsSelectedBranch()
    {
        const string reader = "[\"string\",\"boolean\",\"long\"]";
        const int integerBranch = 2;
        var integer = await AvroResolutionFixture.ValueAsync(Writer, reader, new AvroUnion(0, Value));
        await Assert.That(integer).IsEqualTo(new AvroUnion(integerBranch, (long)Value));
        var text = await AvroResolutionFixture.ValueAsync(Writer, reader, new AvroUnion(1, "text"));
        await Assert.That(text).IsEqualTo(new AvroUnion(0, "text"));
    }

    /// <summary>The first compatible reader branch wins even when a later branch is an exact match.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FirstCompatibleBranchWins()
    {
        const string reader = "[\"double\",\"long\",\"int\"]";
        var value = await AvroResolutionFixture.ValueAsync(Writer, reader, new AvroUnion(0, Value));
        await Assert.That(value).IsEqualTo(new AvroUnion(0, (double)Value));
        const string reordered = "[\"long\",\"double\",\"int\"]";
        var integral = await AvroResolutionFixture.ValueAsync(Writer, reordered, new AvroUnion(0, Value));
        await Assert.That(integral).IsEqualTo(new AvroUnion(0, (long)Value));
    }

    /// <summary>Unselected incompatible branches do not prevent a matching writer branch from resolving.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NonselectedMismatchDoesNotRejectSelectedValue()
    {
        var scalar = await AvroResolutionFixture.ValueAsync(Writer, "\"long\"", new AvroUnion(0, Value));
        await Assert.That(scalar).IsEqualTo((long)Value);
        const string reader = "[\"long\",\"bytes\"]";
        var union = await AvroResolutionFixture.ValueAsync(Writer, reader, new AvroUnion(0, Value));
        await Assert.That(union).IsEqualTo(new AvroUnion(0, (long)Value));
    }

    /// <summary>A selected incompatible branch fails even when another writer branch could have matched.</summary>
    /// <param name="reader">Reader lacking a string-compatible branch.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("\"long\"")]
    [Arguments("[\"long\",\"double\"]")]
    public async Task SelectedMismatchIsRejected(string reader) =>
        await Assert.That(async () => await AvroResolutionFixture.ValueAsync(Writer, reader, new AvroUnion(1, "text"))).Throws<InvalidDataException>();
}
