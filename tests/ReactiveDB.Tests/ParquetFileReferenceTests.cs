// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>FILE locator combination checks.</summary>
public sealed class ParquetFileReferenceTests
{
    /// <summary>Inline field name.</summary>
    private const string Inline = "inline";

    /// <summary>Offset field name.</summary>
    private const string Offset = "offset";

    /// <summary>Size field name.</summary>
    private const string Size = "size";

    /// <summary>File group name.</summary>
    private const string File = "file";

    /// <summary>Checks valid and invalid combinations exhaustively.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Combinations()
    {
        const int count = 16;
        const int inlineBit = 2;
        const int offsetBit = 4;
        const int sizeBit = 8;
        for (var mask = 0; mask < count; mask++)
        {
            var fields = new Dictionary<string, object?>
            {
                ["uri"] = (mask & 1) != 0 ? "images/a" : null,
                [Inline] = (mask & inlineBit) != 0 ? Array.Empty<byte>() : null,
                [Offset] = (mask & offsetBit) != 0 ? 0L : null,
                [Size] = (mask & sizeBit) != 0 ? 0L : null,
            };
            var valid = new[] { 1, inlineBit, 1 | inlineBit, 1 | sizeBit, 1 | inlineBit | sizeBit, 1 | offsetBit | sizeBit, 1 | inlineBit | offsetBit | sizeBit }.Contains(mask);
            if (valid)
            {
                ParquetFileReference.Validate(fields);
            }
            else
            {
                await Assert.That(() => ParquetFileReference.Validate(fields)).Throws<FormatException>();
            }
        }
    }

    /// <summary>Rejects invalid typed values and ranges.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task InvalidFields()
    {
        await Assert.That(static () => ParquetFileReference.Validate(null!)).Throws<ArgumentNullException>();
        foreach (var field in new[] { "uri", Inline, Offset, Size })
        {
            var invalid = new Dictionary<string, object?> { ["uri"] = "s3://bucket/a", [field] = false };
            await Assert.That(() => ParquetFileReference.Validate(invalid)).Throws<FormatException>();
        }

        foreach (var field in new[] { Offset, Size })
        {
            var invalid = new Dictionary<string, object?> { ["uri"] = "a", [Size] = 0L, [field] = -1L };
            await Assert.That(() => ParquetFileReference.Validate(invalid)).Throws<FormatException>();
        }

        await Assert.That(static () => ParquetFileReference.Validate(new Dictionary<string, object?> { ["uri"] = string.Empty })).Throws<FormatException>();
        ParquetFileReference.Validate(new Dictionary<string, object?> { [Inline] = Array.Empty<byte>() });
    }

    /// <summary>Validates present groups and preserves absent optional groups.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task NestedGroups()
    {
        const int fileTag = 19;
        const int binary = 6;
        const int two = 2;
        var schema = new ParquetSchemaRow[]
        {
            new("root", [], 0, null, null, 0, 1, null, null, null, null, null),
            new(File, [File], 1, null, null, 1, 1, null, null, null, fileTag, null),
            new(Inline, [File, Inline], two, binary, null, 1, 0, null, null, null, null, null),
        };
        var bytes = Array.Empty<byte>();
        var rows = ParquetNestedRows.Create(schema, [new([0, 0], [two, 0], [bytes, null])], two, default);
        await Assert.That(rows[1][File]).IsNull();
        var file = (IReadOnlyDictionary<string, object?>)rows[0][File]!;
        await Assert.That(ReferenceEquals(file[Inline], bytes)).IsTrue();
        await Assert.That(() => ParquetNestedRows.Create(schema, [new([0], [1], [null])], 1, default)).Throws<FormatException>();
    }
}
