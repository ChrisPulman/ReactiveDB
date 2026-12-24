// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks equality keys resolved through evolved file schemas.</summary>
public sealed class IcebergEqualityEvolutionTests
{
    /// <summary>Nested data record field.</summary>
    private const string Details = "details";

    /// <summary>Renamed nested equality key.</summary>
    private const string Renamed = "renamed";

    /// <summary>Original equality-delete key.</summary>
    private const string OldId = "old_id";

    /// <summary>Promoted key retained after equality filtering.</summary>
    private const long SurvivingKey = 2L;

    /// <summary>Number of rows retained after deleting one matching key.</summary>
    private const int SurvivorCount = 3;

    /// <summary>Data with a nullable nested record and promoted key.</summary>
    private const string DataSchema = """
        {"type":"record","name":"evolved_row","fields":[
          {"name":"details","type":["null",{"type":"record","name":"nested_key","fields":[
            {"name":"renamed","type":["null","long"]}]}]}]}
        """;

    /// <summary>Resolves a renamed nested long against the original integer delete key.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestedRenamedKeyMatchesPromotedInteger()
    {
        var files = await IcebergEqualityFixture.CreateAsync();
        IReadOnlyDictionary<string, object?>[] input =
        [
            new Dictionary<string, object?> { [Details] = new Dictionary<string, object?> { [Renamed] = 1L } },
            new Dictionary<string, object?> { [Details] = new Dictionary<string, object?> { [Renamed] = SurvivingKey } },
            new Dictionary<string, object?> { [Details] = null },
            new Dictionary<string, object?> { [Details] = new Dictionary<string, object?> { [Renamed] = null } },
        ];
        files["data"] = await EncodeAsync(DataSchema, input);
        var rows = await ReadAsync(files, Resolve).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(SurvivorCount);
        var surviving = (IReadOnlyDictionary<string, object?>)rows[0][Details]!;
        await Assert.That(surviving[Renamed]).IsEqualTo(SurvivingKey);
        await Assert.That(rows[1][Details]).IsNull();
        var nullable = (IReadOnlyDictionary<string, object?>)rows[2][Details]!;
        await Assert.That(nullable[Renamed]).IsNull();

        static IReadOnlyList<string>? Resolve(string path, int fieldId)
        {
            if (fieldId != 1)
            {
                return null;
            }

            return path == "keys" ? [OldId] : [Details, Renamed];
        }
    }

    /// <summary>Projects an absent evolved field as null for equality matching.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullDataMappingProjectsNullEqualityKey()
    {
        const string schema = """{"type":"record","name":"null_key","fields":[{"name":"old_id","type":["null","int"]}]}""";
        var files = await IcebergEqualityFixture.CreateAsync();
        IReadOnlyDictionary<string, object?>[] keys = [new Dictionary<string, object?> { [OldId] = null }];
        files["keys"] = await EncodeAsync(schema, keys);
        var rows = await ReadAsync(files, Resolve).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(0);

        static IReadOnlyList<string>? Resolve(string path, int fieldId) => path == "keys" && fieldId == 1 ? [OldId] : null;
    }

    /// <summary>Rejects a mapped path whose component is absent from the physical data.</summary>
    /// <param name="missingParent">Whether the first path component is missing.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task MissingMappedPhysicalComponentThrows(bool missingParent)
    {
        var files = await IcebergEqualityFixture.CreateAsync();
        IReadOnlyDictionary<string, object?>[] input =
        [
            new Dictionary<string, object?> { [Details] = new Dictionary<string, object?> { [Renamed] = 1L } },
            new Dictionary<string, object?> { [Details] = null },
            new Dictionary<string, object?> { [Details] = null },
            new Dictionary<string, object?> { [Details] = null },
        ];
        files["data"] = await EncodeAsync(DataSchema, input);
        var rows = ReadAsync(files, Resolve);
        await Assert.That(async () => await rows.ToArrayAsync()).Throws<FormatException>();

        IReadOnlyList<string>? Resolve(string path, int fieldId)
        {
            if (fieldId != 1)
            {
                return null;
            }

            if (path == "keys")
            {
                return [OldId];
            }

            return missingParent ? ["missing", Renamed] : [Details, "missing"];
        }
    }

    /// <summary>Reads an equality-delete snapshot with a file-specific field mapping.</summary>
    /// <param name="files">Encoded fixture files.</param>
    /// <param name="resolve">Stable field resolver.</param>
    /// <returns>Surviving snapshot rows.</returns>
    private static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadAsync(
        Dictionary<string, byte[]> files,
        Func<string, int, IReadOnlyList<string>?> resolve)
    {
        return IcebergTable.ReadAsync(IcebergMixedFixture.Snapshot, Open, resolve, CancellationToken.None);

        ValueTask<Stream> Open(string path, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return ValueTask.FromResult<Stream>(new MemoryStream(files[path], false));
        }
    }

    /// <summary>Encodes replacement physical data.</summary>
    /// <param name="schema">Physical Avro schema.</param>
    /// <param name="rows">Physical records.</param>
    /// <returns>Encoded object-container bytes.</returns>
    private static async Task<byte[]> EncodeAsync(string schema, IReadOnlyDictionary<string, object?>[] rows)
    {
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, schema, rows.ToAsyncEnumerable(), AvroCodec.None, CancellationToken.None);
        return stream.ToArray();
    }
}
