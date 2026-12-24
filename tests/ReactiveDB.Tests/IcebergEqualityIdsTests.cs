// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks validation of Iceberg equality-delete field identifiers.</summary>
public sealed class IcebergEqualityIdsTests
{
    /// <summary>The descriptor field that stores equality identifiers.</summary>
    private const string EqualityIdsField = "equality_ids";

    /// <summary>The second sample identifier.</summary>
    private const int SecondId = 2;

    /// <summary>The third sample identifier.</summary>
    private const int ThirdId = 3;

    /// <summary>The maximum permitted number of equality fields.</summary>
    private const int MaximumFields = 256;

    /// <summary>Returns identifiers in ascending order without changing the decoded array.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Parse_UnsortedIdentifiers_ReturnsSortedIdentifiers()
    {
        object?[] ids = [ThirdId, 1, SecondId];
        var file = new Dictionary<string, object?> { [EqualityIdsField] = ids };

        var result = IcebergEqualityIds.Parse(file);

        await Assert.That(result.Length).IsEqualTo(ThirdId);
        await Assert.That(result[0]).IsEqualTo(1);
        await Assert.That(result[1]).IsEqualTo(SecondId);
        await Assert.That(result[2]).IsEqualTo(ThirdId);
        await Assert.That(ids[0]).IsEqualTo(ThirdId);
    }

    /// <summary>Rejects absent, malformed, empty, non-positive, and duplicate identifiers.</summary>
    /// <param name="defect">The invalid descriptor case.</param>
    /// <returns>Test completion.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The fixture defect is unknown.</exception>
    [Test]
    [Arguments("missing")]
    [Arguments("null")]
    [Arguments("not-array")]
    [Arguments("empty")]
    [Arguments("zero")]
    [Arguments("negative")]
    [Arguments("duplicate")]
    [Arguments("long")]
    [Arguments("null-element")]
    [Arguments("string-element")]
    public async Task Parse_InvalidIdentifiers_ThrowsFormatException(string defect)
    {
        var file = new Dictionary<string, object?>();
        if (defect != "missing")
        {
            file[EqualityIdsField] = defect switch
            {
                "null" => null,
                "not-array" => new List<object?> { 1 },
                "empty" => Array.Empty<object?>(),
                "zero" => new object?[] { 0 },
                "negative" => new object?[] { -1 },
                "duplicate" => new object?[] { 1, SecondId, 1 },
                "long" => new object?[] { 1L },
                "null-element" => new object?[] { null },
                "string-element" => new object?[] { "1" },
                _ => throw new ArgumentOutOfRangeException(nameof(defect)),
            };
        }

        await Assert.That(() => IcebergEqualityIds.Parse(file)).Throws<FormatException>();
    }

    /// <summary>Accepts the maximum number of distinct equality fields.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Parse_MaximumFields_Succeeds()
    {
        var file = new Dictionary<string, object?> { [EqualityIdsField] = CreateIds(MaximumFields) };

        var result = IcebergEqualityIds.Parse(file);

        await Assert.That(result.Length).IsEqualTo(MaximumFields);
        await Assert.That(result[MaximumFields - 1]).IsEqualTo(MaximumFields);
    }

    /// <summary>Rejects an array that exceeds the equality field limit.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Parse_TooManyFields_ThrowsInvalidDataException()
    {
        var file = new Dictionary<string, object?> { [EqualityIdsField] = CreateIds(MaximumFields + 1) };

        await Assert.That(() => IcebergEqualityIds.Parse(file)).Throws<InvalidDataException>();
    }

    /// <summary>Creates distinct positive identifiers in the decoded Avro array shape.</summary>
    /// <param name="count">The number of identifiers.</param>
    /// <returns>The decoded identifiers.</returns>
    private static object?[] CreateIds(int count)
    {
        var ids = new object?[count];
        for (var index = 0; index < count; index++)
        {
            ids[index] = index + 1;
        }

        return ids;
    }
}
