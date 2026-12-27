// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>The module identifiers used in Parquet additional authenticated data.</summary>
internal enum ParquetModule
{
    /// <summary>Wire identifier for the footer module.</summary>
    Footer = 0,

    /// <summary>Wire identifier for the column metadata module.</summary>
    ColumnMetadata = 1,

    /// <summary>Wire identifier for the data page module.</summary>
    DataPage = 2,

    /// <summary>Wire identifier for the dictionary page module.</summary>
    DictionaryPage = 3,

    /// <summary>Wire identifier for the data page header module.</summary>
    DataPageHeader = 4,

    /// <summary>Wire identifier for the dictionary page header module.</summary>
    DictionaryPageHeader = 5,

    /// <summary>Wire identifier for the column index module.</summary>
    ColumnIndex = 6,

    /// <summary>Wire identifier for the offset index module.</summary>
    OffsetIndex = 7,

    /// <summary>Wire identifier for the bloom header module.</summary>
    BloomHeader = 8,

    /// <summary>Wire identifier for the bloom bitset module.</summary>
    BloomBitset = 9,
}
