// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Window operations selected by the public call names.</summary>
internal enum SqlWindowOperation
{
    /// <summary>Unrecognized operation.</summary>
    Unknown = 0,

    /// <summary>Row number.</summary>
    RowNumber = 1,

    /// <summary>Peer rank.</summary>
    Rank = 2,

    /// <summary>Dense rank.</summary>
    DenseRank = 3,

    /// <summary>Percent rank.</summary>
    PercentRank = 4,

    /// <summary>Cumulative distribution.</summary>
    CumulativeDistribution = 5,

    /// <summary>Bucket number.</summary>
    Tile = 6,

    /// <summary>Previous row value.</summary>
    Lag = 7,

    /// <summary>Following row value.</summary>
    Lead = 8,

    /// <summary>Nth value.</summary>
    NthValue = 9,

    /// <summary>First value.</summary>
    FirstValue = 10,

    /// <summary>Last value.</summary>
    LastValue = 11,
}
