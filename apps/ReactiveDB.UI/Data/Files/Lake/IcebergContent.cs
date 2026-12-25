// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Files.Lake;

/// <summary>What a file of an Iceberg table holds. The numbers are those of the format.</summary>
internal enum IcebergContent
{
    /// <summary>Rows of the table.</summary>
    Data = 0,

    /// <summary>Positions of deleted rows.</summary>
    PositionDeletes = 1,

    /// <summary>Values of deleted rows.</summary>
    EqualityDeletes = 2,
}
