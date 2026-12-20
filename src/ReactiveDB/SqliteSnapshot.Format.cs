// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>SQLite format constants from the file-format specification.</summary>
public sealed partial class SqliteSnapshot
{
    /// <summary>Format constant ByteBits.</summary>
    private const int ByteBits = 8;

    /// <summary>Format constant CellContentOffset.</summary>
    private const int CellContentOffset = 5;

    /// <summary>Format constant CellCountOffset.</summary>
    private const int CellCountOffset = 3;

    /// <summary>Format constant ChangeCounterOffset.</summary>
    private const int ChangeCounterOffset = 24;

    /// <summary>Format constant ContinuationBit.</summary>
    private const int ContinuationBit = 128;

    /// <summary>Format constant DefaultBufferSize.</summary>
    private const int DefaultBufferSize = 4_096;

    /// <summary>Format constant EncodingOffset.</summary>
    private const int EncodingOffset = 56;

    /// <summary>Format constant FirstVariableSerial.</summary>
    private const int FirstVariableSerial = 12;

    /// <summary>Format constant FloatSerial.</summary>
    private const int FloatSerial = 7;

    /// <summary>Format constant HeaderBytes.</summary>
    private const int HeaderBytes = 100;

    /// <summary>Format constant IndexInterior.</summary>
    private const int IndexInterior = 2;

    /// <summary>Format constant IndexLeaf.</summary>
    private const int IndexLeaf = 10;

    /// <summary>Format constant InteriorHeaderBytes.</summary>
    private const int InteriorHeaderBytes = 12;

    /// <summary>Format constant LatestSchemaFormat.</summary>
    private const int LatestSchemaFormat = 4;

    /// <summary>Format constant LeafFractionOffset.</summary>
    private const int LeafFractionOffset = 23;

    /// <summary>Format constant LeafHeaderBytes.</summary>
    private const int LeafHeaderBytes = 8;

    /// <summary>Format constant MaximumColumns.</summary>
    private const int MaximumColumns = 32_767;

    /// <summary>Format constant MaximumDepth.</summary>
    private const int MaximumDepth = 64;

    /// <summary>Format constant MaximumFraction.</summary>
    private const int MaximumFraction = 64;

    /// <summary>Format constant MaximumFractionOffset.</summary>
    private const int MaximumFractionOffset = 21;

    /// <summary>Format constant MaximumPageSize.</summary>
    private const int MaximumPageSize = 65_536;

    /// <summary>Format constant MaximumPayloadAdjustment.</summary>
    private const int MaximumPayloadAdjustment = 35;

    /// <summary>Format constant MaximumVisitedPages.</summary>
    private const int MaximumVisitedPages = 1_000_000;

    /// <summary>Format constant MinimumFraction.</summary>
    private const int MinimumFraction = 32;

    /// <summary>Format constant MinimumFractionOffset.</summary>
    private const int MinimumFractionOffset = 22;

    /// <summary>Format constant MinimumPageSize.</summary>
    private const int MinimumPageSize = 512;

    /// <summary>Format constant MinimumPayloadAdjustment.</summary>
    private const int MinimumPayloadAdjustment = 23;

    /// <summary>Format constant MinimumUsableSize.</summary>
    private const int MinimumUsableSize = 480;

    /// <summary>Format constant PageCountOffset.</summary>
    private const int PageCountOffset = 28;

    /// <summary>Format constant PageSizeOffset.</summary>
    private const int PageSizeOffset = 16;

    /// <summary>Format constant PayloadFractionDenominator.</summary>
    private const int PayloadFractionDenominator = 255;

    /// <summary>Format constant ReadVersionOffset.</summary>
    private const int ReadVersionOffset = 19;

    /// <summary>Format constant ReservedOffset.</summary>
    private const int ReservedOffset = 20;

    /// <summary>Format constant RightChildOffset.</summary>
    private const int RightChildOffset = 8;

    /// <summary>Format constant SchemaColumnCount.</summary>
    private const int SchemaColumnCount = 5;

    /// <summary>Format constant SchemaFormatOffset.</summary>
    private const int SchemaFormatOffset = 44;

    /// <summary>Format constant SchemaRootIndex.</summary>
    private const int SchemaRootIndex = 3;

    /// <summary>Format constant SchemaSqlIndex.</summary>
    private const int SchemaSqlIndex = 4;

    /// <summary>Format constant SchemaTableNameIndex.</summary>
    private const int SchemaTableNameIndex = 2;

    /// <summary>Format constant ShortVarintBytes.</summary>
    private const int ShortVarintBytes = 8;

    /// <summary>Format constant SignatureBytes.</summary>
    private const int SignatureBytes = 16;

    /// <summary>Format constant TableInterior.</summary>
    private const int TableInterior = 5;

    /// <summary>Format constant TableLeaf.</summary>
    private const int TableLeaf = 13;

    /// <summary>Format constant Utf16BeCode.</summary>
    private const int Utf16BeCode = 3;

    /// <summary>Format constant Utf16LeCode.</summary>
    private const int Utf16LeCode = 2;

    /// <summary>Format constant Utf8Code.</summary>
    private const int Utf8Code = 1;

    /// <summary>Format constant VarintBits.</summary>
    private const int VarintBits = 7;

    /// <summary>Format constant VarintMask.</summary>
    private const int VarintMask = 127;

    /// <summary>Format constant VersionValidOffset.</summary>
    private const int VersionValidOffset = 92;

    /// <summary>Format constant WriteVersionOffset.</summary>
    private const int WriteVersionOffset = 18;

    /// <summary>Format constant ZeroSerial.</summary>
    private const int ZeroSerial = 8;
}
