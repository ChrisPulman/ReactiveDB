// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks excluded collection fields still validate their block structure and contents.</summary>
public sealed class AvroColumnSkippedCollectionsTests
{
    /// <summary>Record with a selected integer and an excluded collection.</summary>
    private const string Schema = """{"type":"record","name":"Row","fields":[{"name":"id","type":"int"},{"name":"skipped","type":{"type":"map","values":"int"}}]}""";

    /// <summary>Padding key length leaving room for independent malformed wire vectors.</summary>
    private const int PaddingLength = 64;

    /// <summary>Encoded width of the first integer field.</summary>
    private const int IdBytes = 1;

    /// <summary>Duplicate keys, excessive cumulative counts and invalid negative blocks cannot hide behind projection.</summary>
    /// <param name="hex">Independent malformed map encoding.</param>
    /// <param name="truncated">Whether the declared length exceeds the remaining data.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("0202610E0202611000", false)]
    [Arguments("0202610E80897A00", false)]
    [Arguments("010202610E00", false)]
    [Arguments("0180808001", true)]
    public async Task InvalidExcludedMapsAreRejected(string hex, bool truncated)
    {
        await using var source = new MemoryStream();
        await AvroFile.WriteAsync(source, Schema, Rows(), AvroCodec.None, 1, CancellationToken.None);
        var index = await AvroFile.ReadIndexAsync(source, CancellationToken.None);
        var bytes = source.ToArray();
        var offset = checked((int)index.Blocks[0].PayloadOffset) + IdBytes;
        var invalid = Convert.FromHexString(hex);
        invalid.CopyTo(bytes, offset);
        await using var changed = new MemoryStream(bytes);
        var rows = AvroFile.ReadColumnsAsync(changed, index, ["id"], CancellationToken.None);
        if (truncated)
        {
            await Assert.That(async () => await rows.ToArrayAsync()).Throws<EndOfStreamException>();
        }
        else
        {
            await Assert.That(async () => await rows.ToArrayAsync()).Throws<InvalidDataException>();
        }

        await Assert.That(changed.CanRead).IsTrue();
    }

    /// <summary>Supplies enough valid original collection bytes to mutate without changing container framing.</summary>
    /// <returns>One record.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows()
    {
        await Task.CompletedTask;
        yield return new Dictionary<string, object?> { ["id"] = 0, ["skipped"] = new Dictionary<string, object?> { [new string('x', PaddingLength)] = 1 } };
    }
}
