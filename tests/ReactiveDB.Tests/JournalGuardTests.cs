// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Checks typed journal framing before recovery mutates an index.</summary>
public sealed class JournalGuardTests
{
    /// <summary>Rejects malformed records and retains the previous snapshot.</summary>
    /// <param name="json">Malformed delta.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("null")]
    [Arguments("[]")]
    [Arguments("[\"items\",1,[]]")]
    [Arguments("[\"items\",1,[],[],0]")]
    [Arguments("[\"items\",null,[],[]]")]
    [Arguments("[\"items\",1.5,[],[]]")]
    [Arguments("[\"items\",9223372036854775808,[],[]]")]
    [Arguments("[\"items\",-1,[],[]]")]
    [Arguments("[\"items\",1,null,[]]")]
    [Arguments("[\"items\",1,[],null]")]
    [Arguments("[\"items\",1,[\"bad\"],[]]")]
    [Arguments("[\"items\",1,[],[\"bad\"]]")]
    public async Task RejectsMalformedDelta(string json)
    {
        using var document = JsonDocument.Parse(json);
        var definition = new TableDefinition<int, int>("items", static row => row);
        var previous = new Table<int, int>(definition);
        await Assert.That(() => TableJournal<int, int>.Apply(document.RootElement, previous, definition, StorageJsonContext.Default.Int32Array, CancellationToken.None)).Throws<InvalidDataException>();
        await Assert.That(previous.Current.Rows.Count).IsEqualTo(0);
    }

    /// <summary>Accepts empty delta arrays and preserves the full version range.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task AcceptsEmptyDelta()
    {
        using var document = JsonDocument.Parse("[\"items\",9223372036854775807,[],[]]");
        var definition = new TableDefinition<int, int>("items", static row => row);
        var previous = new Table<int, int>(definition);
        var recovered = (Table<int, int>)TableJournal<int, int>.Apply(document.RootElement, previous, definition, StorageJsonContext.Default.Int32Array, CancellationToken.None);
        await Assert.That(recovered.Version).IsEqualTo(long.MaxValue);
    }

    /// <summary>Rejects impossible lengths before any allocation.</summary>
    /// <param name="length">Invalid file length.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(-1L)]
    [Arguments(32L)]
    [Arguments(long.MaxValue)]
    public async Task RejectsUnsafeLength(long length) =>
        await Assert.That(() => JournalFiles.ValidateLength(length)).Throws<InvalidDataException>();

    /// <summary>Accepts the minimum payload and runtime buffer boundary.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task AcceptsSafeLengths()
    {
        const int minimumLength = System.Security.Cryptography.SHA256.HashSizeInBytes + 1;
        await Assert.That(JournalFiles.ValidateLength(minimumLength)).IsEqualTo(minimumLength);
        await Assert.That(JournalFiles.ValidateLength(Array.MaxLength)).IsEqualTo(Array.MaxLength);
    }

    /// <summary>Normalizes invalid JSON and allows retry after repairing the published file.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RepairsMalformedPayload()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            var malformed = "["u8.ToArray();
            await File.WriteAllBytesAsync(path, [.. System.Security.Cryptography.SHA256.HashData(malformed), .. malformed]);
            await Assert.That(async () =>
            {
                using var rejected = await JournalFiles.ReadAsync(path, CancellationToken.None);
            }).Throws<InvalidDataException>();
            var repaired = "[]"u8.ToArray();
            await File.WriteAllBytesAsync(path, [.. System.Security.Cryptography.SHA256.HashData(repaired), .. repaired]);
            using var recovered = await JournalFiles.ReadAsync(path, CancellationToken.None);
            await Assert.That(recovered.RootElement.GetArrayLength()).IsEqualTo(0);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
