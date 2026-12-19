// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Resolution of a written Parquet TIME or TIMESTAMP column.</summary>
public enum ParquetTimeUnit
{
    /// <summary>Thousandths of a second.</summary>
    Milliseconds = 0,

    /// <summary>Millionths of a second.</summary>
    Microseconds = 1,

    /// <summary>Billionths of a second.</summary>
    Nanoseconds = 2,
}
