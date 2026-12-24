// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if FULL_RELEASE
using ReactiveDB;

namespace Smoke;

/// <summary>Checks raw LZO1X match decoding through public ORC metadata in Native AOT.</summary>
internal static class OrcLzoChecks
{
    /// <summary>Reads an independently encoded codec-three footer with a real overlapping copy.</summary>
    /// <returns>Whether the decoded metadata contains the expected matched field name.</returns>
    internal static bool Verify()
    {
        // The footer has three ORC blocks: nine original prefix bytes, seven LZO
        // bytes, and 29 original suffix bytes. Encoded footer length is 54.
        // LZO 12 61 emits one 'a'; 60 00 copies four bytes at distance one,
        // including overlapping history. The mandatory end marker is 11 00 00.
        // The suffix also contains user metadata, statistics, row index stride,
        // calendar and software version fields.
        const string fileHex =
            "4F5243"
            + "130000220C080C1201011A05"
            + "0E000012616000110000"
            + "3B00002202080330002A070A016B120201023A02080040800158026203616F74"
            + "08361003188008"
            + "07";
        var metadata = OrcFile.ReadMetadata(Convert.FromHexString(fileHex));
        return SchemaMatches(metadata) && DetailsMatch(metadata);
    }

    /// <summary>Checks the structure and overlapping LZO copy.</summary>
    /// <param name="metadata">Decoded directory.</param>
    /// <returns>Whether the schema matches.</returns>
    private static bool SchemaMatches(OrcMetadata metadata)
    {
        const int expectedTypes = 2;
        const int structKind = 12;
        const int integerKind = 3;
        return metadata.RowCount == 0
            && metadata.Stripes.Count == 0
            && metadata.Types.Count == expectedTypes
            && metadata.Types[0].Kind == structKind
            && metadata.Types[0].Children.Count == 1
            && metadata.Types[0].Children[0] == 1
            && metadata.Types[0].FieldNames.Count == 1
            && metadata.Types[0].FieldNames[0] == "aaaaa"
            && metadata.Types[1].Kind == integerKind;
    }

    /// <summary>Checks optional file metadata.</summary>
    /// <param name="metadata">Decoded directory.</param>
    /// <returns>Whether all optional fields match.</returns>
    private static bool DetailsMatch(OrcMetadata metadata)
    {
        const uint expectedStride = 128;
        return metadata.Calendar == OrcCalendar.ProlepticGregorian
            && metadata.RowIndexStride == expectedStride
            && metadata.SoftwareVersion == "aot"
            && metadata.UserMetadata.TryGetValue("k", out var entry)
            && entry.Span.SequenceEqual("\u0001\u0002"u8)
            && metadata.Statistics.Count == 1
            && metadata.Statistics[0].NumberOfValues == 0;
    }
}
#endif
