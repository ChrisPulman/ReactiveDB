// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Stored CSV rejects exposed as catalog rows.</summary>
internal sealed partial class SqlInformation
{
    /// <summary>Position, column and reason of each stored reject.</summary>
    private static readonly SqlMetadata RejectsMetadata = new("query_id scan_id file record_number field_number column_name column_type error_code error_type");

    /// <summary>Reader settings and counts of each file with stored rejects.</summary>
    private static readonly SqlMetadata RejectScansMetadata = new(
        "query_id scan_id file delimiter quote escape comment null_string header skip column_names column_types rejected_records stored_rejects");
}
