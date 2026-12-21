// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Temporal dictionary value compatibility.</summary>
public sealed class ArrowTemporalDictionaryTests
{
    /// <summary>Timestamp Tag.</summary>
    private const byte TimestampTag = 10;

    /// <summary>Dictionary Tag.</summary>
    private const byte DictionaryTag = 2;

    /// <summary>Dictionary Id.</summary>
    private const long DictionaryId = 7L;

    /// <summary>Checks shared dictionary metadata through the public reader.</summary>
    /// <param name="kind">Second logical kind.</param>
    /// <param name="unit">Second unit.</param>
    /// <param name="zone">Second timezone.</param>
    /// <param name="compatible">Expected compatibility.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments((byte)10, (short)0, "UTC", true)]
    [Arguments((byte)10, (short)1, "UTC", false)]
    [Arguments((byte)10, (short)0, "Europe/London", false)]
    [Arguments((byte)18, (short)0, "", false)]
    public async Task SharedTemporalDictionary(byte kind, short unit, string zone, bool compatible)
    {
        var first = Field("a", TimestampTag, 0, "UTC");
        var second = Field("b", kind, unit, zone);
        var batch = ArrowFlatBuilder.Batch(1, [1, 0], [0, 0, 0, sizeof(long)]);
        var header = new SortedDictionary<int, object> { [0] = DictionaryId, [1] = batch };
        var dictionary = ArrowFlatBuilder.Frame(ArrowFlatBuilder.Message(DictionaryTag, header, sizeof(long)), new byte[sizeof(long)]);
        const int columnCount = 2;
        var indices = ArrowFlatBuilder.BatchFrame(ArrowFlatBuilder.Batch(1, [1, 0, 1, 0], [0, 0, 0, sizeof(int), 0, 0, sizeof(long), sizeof(int)]), new byte[sizeof(long) * columnCount]);
        await using var stream = new MemoryStream([.. ArrowFlatBuilder.SchemaFrame(first, second), .. dictionary, .. indices]);
        if (!compatible)
        {
            await Assert.That(async () => await ArrowIpc.ReadBatchesAsync(stream, CancellationToken.None).SingleAsync()).Throws<FormatException>();
            return;
        }

        var result = await ArrowIpc.ReadBatchesAsync(stream, CancellationToken.None).SingleAsync();
        await Assert.That(result.GetValue(0, 0)).IsEqualTo(DateTimeOffset.UnixEpoch);
        await Assert.That(result.GetValue(0, 1)).IsEqualTo(DateTimeOffset.UnixEpoch);
    }

    /// <summary>Builds a dictionary field.</summary>
    /// <param name="name">Column name.</param>
    /// <param name="kind">Logical type.</param>
    /// <param name="unit">Temporal unit.</param>
    /// <param name="zone">Timezone metadata.</param>
    /// <returns>Field table.</returns>
    private static SortedDictionary<int, object> Field(string name, byte kind, short unit, string zone)
    {
        var type = new SortedDictionary<int, object> { [0] = unit };
        if (kind == TimestampTag)
        {
            type[1] = zone;
        }

        return new() { [0] = name, [1] = true, [2] = kind, [3] = type, [4] = new SortedDictionary<int, object> { [0] = DictionaryId } };
    }
}
