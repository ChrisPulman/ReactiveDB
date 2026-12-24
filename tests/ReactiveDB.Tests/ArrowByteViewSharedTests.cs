// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Shared dictionary compatibility for byte view fields.</summary>
public sealed class ArrowByteViewSharedTests
{
    /// <summary>Dictionary message tag.</summary>
    private const byte DictionaryTag = 2;

    /// <summary>Binary logical type tag.</summary>
    private const byte BinaryTag = 4;

    /// <summary>UTF-8 logical type tag.</summary>
    private const byte Utf8Tag = 5;

    /// <summary>Binary view logical type tag.</summary>
    private const byte BinaryViewTag = 23;

    /// <summary>UTF-8 view logical type tag.</summary>
    private const byte Utf8ViewTag = 24;

    /// <summary>Shared dictionary identifier.</summary>
    private const long DictionaryId = 7;

    /// <summary>Dictionary encoding field index.</summary>
    private const int DictionaryField = 4;

    /// <summary>Rejects a shared dictionary when view and non-view values have different layouts.</summary>
    /// <param name="firstKind">First field's logical type.</param>
    /// <param name="secondKind">Second field's logical type.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(BinaryViewTag, BinaryTag)]
    [Arguments(BinaryTag, BinaryViewTag)]
    [Arguments(Utf8ViewTag, Utf8Tag)]
    [Arguments(Utf8Tag, Utf8ViewTag)]
    public async Task ReadBatchesAsync_IncompatibleSharedDictionary_ThrowsFormatException(byte firstKind, byte secondKind)
    {
        var schema = ArrowFlatBuilder.SchemaFrame(Field("first", firstKind), Field("second", secondKind));
        var values = ArrowFlatBuilder.Batch(0, [0, 0], [0, 0, 0, 0]);
        var dictionary = ArrowFlatBuilder.Frame(ArrowFlatBuilder.Message(DictionaryTag, new() { [0] = DictionaryId, [1] = values }, 0), []);
        await using var stream = new MemoryStream([.. schema, .. dictionary]);

        var error = await Assert.That(() => ArrowIpcTests.ReadAllAsync(stream, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(error!.Message).Contains("incompatible value types");
    }

    /// <summary>Creates a field that references the shared dictionary.</summary>
    /// <param name="name">Field name.</param>
    /// <param name="kind">Logical type tag.</param>
    /// <returns>The field metadata.</returns>
    private static SortedDictionary<int, object> Field(string name, byte kind)
    {
        var field = ArrowFlatBuilder.Field(name, kind, true);
        field[DictionaryField] = new SortedDictionary<int, object> { [0] = DictionaryId };
        return field;
    }
}
