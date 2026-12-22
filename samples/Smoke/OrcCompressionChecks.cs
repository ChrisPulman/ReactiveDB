// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if FULL_RELEASE
using ReactiveDB;

namespace Smoke;

/// <summary>Checks compressed ORC metadata in the Native AOT smoke application.</summary>
internal static class OrcCompressionChecks
{
    /// <summary>Reads the same footer using each supported additional compression codec.</summary>
    /// <returns>Whether each footer describes the expected empty file and schema.</returns>
    internal static bool Verify()
    {
        // Each footer describes struct<v:int> and zero rows. An ignored protobuf
        // field containing 32 repeated bytes permits compact copy/RLE sequences.
        // The ORC block headers mark the following codec payloads as compressed.
        const string snappy = "4F524330000032482208080C1201011A01762202080330007220417A0100081B100218800807";
        const string lz4 = "4F52433C0000FF042208080C1201011A01762202080330007220410100075041414141410821100418800807";
        const string zstd = "4F52433E000028B52FFD20329000002208080C1201011A01762202080330007220030100410822100518800807";

        return VerifyMetadata(snappy) && VerifyMetadata(lz4) && VerifyMetadata(zstd);
    }

    /// <summary>Validates the decoded schema.</summary>
    /// <param name="hex">Encoded ORC file.</param>
    /// <returns>Whether the original metadata was recovered.</returns>
    private static bool VerifyMetadata(string hex)
    {
        const int typeCount = 2;
        const int structKind = 12;
        const int integerKind = 3;
        var metadata = OrcFile.ReadMetadata(Convert.FromHexString(hex));
        return metadata.RowCount == 0
            && metadata.Stripes.Count == 0
            && metadata.Types.Count == typeCount
            && metadata.Types[0].Kind == structKind
            && metadata.Types[0].Children.Count == 1
            && metadata.Types[0].Children[0] == 1
            && metadata.Types[0].FieldNames.Count == 1
            && metadata.Types[0].FieldNames[0] == "v"
            && metadata.Types[1].Kind == integerKind;
    }
}
#endif
