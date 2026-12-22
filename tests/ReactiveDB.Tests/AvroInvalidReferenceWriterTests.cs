// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Invalid named Avro references and referenced record values.</summary>
public sealed class AvroInvalidReferenceWriterTests
{
    /// <summary>Rejects a reference before its definition without writing or enumerating records.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsForwardReferenceBeforeWritingOrEnumerating()
    {
        const string schema = """{"type":"record","name":"R","fields":[{"name":"first","type":"I"},{"name":"second","type":{"type":"record","name":"I","fields":[]}}]}""";
        var records = new TrackedRecords();
        await using var stream = new MemoryStream();

        await Assert.That(async () => await AvroFile.WriteAsync(stream, schema, records)).Throws<InvalidDataException>();
        await Assert.That(stream.Length).IsEqualTo(0L);
        await Assert.That(records.Enumerated).IsFalse();
    }

    /// <summary>Rejects invalid values in a record used through a named reference.</summary>
    /// <param name="missing">Whether the required field is missing rather than having the wrong type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task RejectsInvalidReferencedRecord(bool missing)
    {
        const string schema = """{"type":"record","name":"R","fields":[{"name":"first","type":{"type":"record","name":"I","fields":[{"name":"value","type":"int"}]}},{"name":"second","type":"I"}]}""";
        var invalid = new Dictionary<string, object?>();
        if (!missing)
        {
            invalid["value"] = "wrong type";
        }

        await using var stream = new MemoryStream();
        await Assert.That(async () => await AvroFile.WriteAsync(stream, schema, Records(invalid))).Throws<InvalidDataException>();
        await Assert.That(stream.Length > 0).IsTrue();
    }

    /// <summary>Provides a record with a valid definition-site value and an invalid referenced value.</summary>
    /// <param name="invalid">The invalid referenced record.</param>
    /// <returns>The fixture record.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Records(IReadOnlyDictionary<string, object?> invalid)
    {
        await Task.CompletedTask;
        yield return new Dictionary<string, object?> { ["first"] = new Dictionary<string, object?> { ["value"] = 1 }, ["second"] = invalid };
    }

    /// <summary>Records whether the writer requests an enumerator.</summary>
    private sealed class TrackedRecords : IAsyncEnumerable<IReadOnlyDictionary<string, object?>>
    {
        /// <summary>Gets a value indicating whether enumeration was requested.</summary>
        public bool Enumerated { get; private set; }

        /// <inheritdoc/>
        public IAsyncEnumerator<IReadOnlyDictionary<string, object?>> GetAsyncEnumerator(CancellationToken cancellationToken = default)
        {
            Enumerated = true;
            return Records(new Dictionary<string, object?>()).GetAsyncEnumerator(cancellationToken);
        }
    }
}
