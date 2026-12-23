// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Data encodings supported for live Iceberg manifest entries.</summary>
public enum IcebergFileFormat
{
    /// <summary>Apache Parquet columnar file.</summary>
    Parquet = 0,

    /// <summary>Apache Avro object container.</summary>
    Avro = 1,

    /// <summary>Apache ORC columnar file.</summary>
    Orc = 2,
}
