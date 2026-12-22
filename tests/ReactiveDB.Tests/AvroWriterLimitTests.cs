// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies container length checks before a malformed block can reach the destination.</summary>
public sealed class AvroWriterLimitTests
{
    /// <summary>Maximum byte payload.</summary>
    private const int Limit = 64 * 1024 * 1024;

    /// <summary>Checks both the value and the full encoded block limit.</summary>
    /// <param name="extra">Bytes past the value limit.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    public async Task RejectsLargeBytes(int extra)
    {
        const string schema = """{"type":"record","name":"r","fields":[{"name":"v","type":"bytes"}]}""";
        await CheckAsync(schema, GC.AllocateUninitializedArray<byte>(Limit + extra));
    }

    /// <summary>Rejects unpaired UTF-16 surrogates rather than encoding replacement text.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsInvalidText()
    {
        const string schema = """{"type":"record","name":"r","fields":[{"name":"v","type":"string"}]}""";
        await CheckAsync(schema, "\ud800");
    }

    /// <summary>Rejects maps whose declared size or keys disagree with enumeration.</summary>
    /// <param name="count">Reported number of entries.</param>
    /// <param name="second">Second key.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1_000_001, "b")]
    [Arguments(1, "b")]
    [Arguments(3, "b")]
    [Arguments(2, "a")]
    [Arguments(2, null)]
    public async Task RejectsBrokenMap(int count, string? second)
    {
        const string schema = """{"type":"record","name":"r","fields":[{"name":"v","type":{"type":"map","values":"int"}}]}""";
        await CheckAsync(schema, new InvalidMap(count, second));
    }

    /// <summary>Verifies that a single invalid value fails the export.</summary>
    /// <param name="schema">Record schema.</param>
    /// <param name="value">Invalid value.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(string schema, object value)
    {
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { ["v"] = value }];
        await using var destination = new MemoryStream();
        await Assert.That(async () => await AvroFile.WriteAsync(destination, schema, rows.ToAsyncEnumerable(), CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Supplies an invalid map without allocating a large dictionary.</summary>
    /// <param name="count">Declared entry count.</param>
    /// <param name="second">Second key.</param>
    private sealed class InvalidMap(int count, string? second) : Dictionary<string, object?>, IReadOnlyDictionary<string, object?>
    {
        /// <inheritdoc/>
        int IReadOnlyCollection<KeyValuePair<string, object?>>.Count => count;

        /// <inheritdoc/>
        IEnumerator<KeyValuePair<string, object?>> IEnumerable<KeyValuePair<string, object?>>.GetEnumerator()
        {
            yield return new("a", 1);
            yield return new(second!, 1);
        }
    }
}
