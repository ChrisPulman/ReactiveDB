// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Unicode reference names are compared exactly after JSON decoding.</summary>
public sealed class IcebergUnicodeReferenceTests
{
    /// <summary>Resolves escaped BMP and surrogate-pair characters against literal names.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ResolvesEscapedUnicodeNames()
    {
        const string metadata = """
            {"format-version":2,"refs":{
              "caf\u00e9":{"snapshot-id":1,"type":"branch"},
              "release-\ud83d\ude80":{"snapshot-id":2,"type":"tag"}},
             "snapshots":[{"snapshot-id":1,"manifest-list":"cafe"},
                          {"snapshot-id":2,"manifest-list":"rocket"}]}
            """;
        await using var first = Json(metadata);
        await using var second = Json(metadata);

        var cafe = await IcebergTable.ReadReferenceAsync(first, "café", CancellationToken.None);
        var rocket = await IcebergTable.ReadReferenceAsync(second, "release-🚀", CancellationToken.None);

        await Assert.That(cafe!.ManifestList).IsEqualTo("cafe");
        await Assert.That(rocket!.ManifestList).IsEqualTo("rocket");
    }

    /// <summary>Preserves case and normalization distinctions in reference names.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task MatchesNamesOrdinally()
    {
        const string metadata = """
            {"format-version":2,"refs":{
              "café":{"snapshot-id":1,"type":"branch"},
              "cafe\u0301":{"snapshot-id":2,"type":"branch"},
              "CAFÉ":{"snapshot-id":3,"type":"tag"}},
             "snapshots":[{"snapshot-id":1,"manifest-list":"composed"},
                          {"snapshot-id":2,"manifest-list":"decomposed"},
                          {"snapshot-id":3,"manifest-list":"upper"}]}
            """;
        await using var first = Json(metadata);
        await using var second = Json(metadata);
        await using var third = Json(metadata);

        var composed = await IcebergTable.ReadReferenceAsync(first, "café", CancellationToken.None);
        var decomposed = await IcebergTable.ReadReferenceAsync(second, "cafe\u0301", CancellationToken.None);
        var upper = await IcebergTable.ReadReferenceAsync(third, "CAFÉ", CancellationToken.None);

        await Assert.That(composed!.ManifestList).IsEqualTo("composed");
        await Assert.That(decomposed!.ManifestList).IsEqualTo("decomposed");
        await Assert.That(upper!.ManifestList).IsEqualTo("upper");
    }

    /// <summary>Rejects equivalent literal and escaped property names as duplicates.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RejectsDuplicateDecodedNames()
    {
        await using var stream = Json("""
            {"format-version":2,"refs":{
              "café":{"snapshot-id":1,"type":"branch"},
              "caf\u00e9":{"snapshot-id":2,"type":"tag"}},
             "snapshots":[{"snapshot-id":1,"manifest-list":"first"},
                          {"snapshot-id":2,"manifest-list":"second"}]}
            """);

        await Assert.That(async () => await IcebergTable.ReadReferenceAsync(stream, "café", CancellationToken.None)).Throws<FormatException>();
    }

    /// <summary>Creates a UTF-8 metadata stream.</summary>
    /// <param name="text">JSON text.</param>
    /// <returns>A caller-owned stream.</returns>
    private static MemoryStream Json(string text) => new(Encoding.UTF8.GetBytes(text));
}
