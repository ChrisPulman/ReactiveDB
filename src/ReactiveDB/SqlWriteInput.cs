// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Tracks logical record numbers while COPY feeds rows to the insert writer.</summary>
/// <param name="value">Bound source.</param>
/// <param name="options">File format and header policy.</param>
/// <param name="multiple">Whether to count only data rows across files.</param>
[System.Diagnostics.DebuggerDisplay("{Value}")]
internal sealed class SqlWriteInput(SqlResult value, SqlTransferOptions options, bool multiple)
{
    /// <summary>Number of records before the next data row.</summary>
    private long _record = options.Header && !multiple ? 1 : 0;

    /// <summary>Gets the bound data stream.</summary>
    internal SqlResult Value { get; } = value;

    /// <summary>Advances once per inserted source row, before conversion.</summary>
    /// <returns>CSV record number or zero for other formats.</returns>
    internal long NextRecord()
    {
        if (options.Format != SqlTransferFormat.Csv)
        {
            return 0;
        }

        _record++;
        return _record;
    }
}
