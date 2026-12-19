// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>File formats accepted by SQL COPY, EXPORT DATABASE and IMPORT DATABASE.</summary>
internal enum SqlTransferFormat
{
    /// <summary>Comma-separated values with canonical SQL text.</summary>
    Csv = 0,

    /// <summary>JSON Lines, or one JSON array when requested.</summary>
    Json = 1,

    /// <summary>Apache Parquet.</summary>
    Parquet = 2,
}
