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
        // bytes, and six original suffix bytes. Encoded footer length is 31.
        // LZO 12 61 emits one 'a'; 60 00 copies four bytes at distance one,
        // including overlapping history. The mandatory end marker is 11 00 00.
        const string fileHex =
            "4F5243"
            + "130000220C080C1201011A05"
            + "0E000012616000110000"
            + "0D0000220208033000"
            + "081F1003188008"
            + "07";
        const int expectedTypes = 2;
        const int structKind = 12;
        const int integerKind = 3;
        var metadata = OrcFile.ReadMetadata(Convert.FromHexString(fileHex));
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
}
#endif
