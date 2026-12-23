// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks invalid values passed to general Avro union writers.</summary>
public sealed class AvroUnionWriteErrorsTests
{
    /// <summary>Three branches including null, requiring an explicit union wrapper.</summary>
    private const string Multiple = "[\"null\",\"int\",\"string\"]";

    /// <summary>Two nonnullable branches also requiring an explicit wrapper.</summary>
    private const string Pair = "[\"int\",\"string\"]";

    /// <summary>A single branch still requires an explicit wrapper.</summary>
    private const string Single = "[\"int\"]";

    /// <summary>Record field containing the union value.</summary>
    private const string Field = "value";

    /// <summary>Rejects missing wrappers, invalid branch indices and mismatched branch values.</summary>
    /// <param name="union">Union schema JSON.</param>
    /// <param name="wrapped">Whether to construct an Avro union wrapper.</param>
    /// <param name="index">Requested branch index.</param>
    /// <param name="payload">Branch payload or unwrapped value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Multiple, false, 0, null)]
    [Arguments(Multiple, false, 0, 1)]
    [Arguments(Multiple, false, 0, "text")]
    [Arguments(Pair, false, 0, 1)]
    [Arguments(Single, false, 0, 1)]
    [Arguments(Single, false, 0, null)]
    [Arguments(Multiple, true, -1, null)]
    [Arguments(Multiple, true, 3, null)]
    [Arguments(Multiple, true, int.MinValue, null)]
    [Arguments(Multiple, true, int.MaxValue, null)]
    [Arguments(Multiple, true, 0, 1)]
    [Arguments(Multiple, true, 1, null)]
    [Arguments(Multiple, true, 1, "not-an-integer")]
    [Arguments(Multiple, true, 2, null)]
    [Arguments(Multiple, true, 2, 1)]
    [Arguments(Pair, true, 2, "text")]
    [Arguments(Single, true, 1, 1)]
    public async Task InvalidUnionValues_ThrowInvalidData(string union, bool wrapped, int index, object? payload)
    {
        var value = wrapped ? new AvroUnion(index, payload) : payload;
        await RejectAsync(union, value);
    }

    /// <summary>Rejects a lookalike pair rather than treating it as an Avro union wrapper.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task WrongWrapperType_IsRejected() =>
        RejectAsync(Multiple, new KeyValuePair<int, object?>(1, 1));

    /// <summary>Attempts to write one record with the supplied field value.</summary>
    /// <param name="union">Union schema JSON.</param>
    /// <param name="value">Value to reject.</param>
    /// <returns>Test completion.</returns>
    private static async Task RejectAsync(string union, object? value)
    {
        var schema = $"{{\"type\":\"record\",\"name\":\"TestRecord\",\"fields\":[{{\"name\":\"{Field}\",\"type\":{union}}}]}}";
        IReadOnlyDictionary<string, object?>[] records = [new Dictionary<string, object?> { [Field] = value }];
        await using var output = new MemoryStream();
        await Assert.That(async () => await AvroFile.WriteAsync(output, schema, records.ToAsyncEnumerable(), cancellationToken: CancellationToken.None))
            .Throws<InvalidDataException>();
        await Assert.That(output.CanWrite).IsTrue();
    }
}
