// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB;

/// <summary>Streams CSV records.</summary>
public static partial class Csv
{
    /// <summary>Writes encoded CSV records while leaving the destination open.</summary>
    /// <param name="rows">Input records.</param>
    /// <param name="stream">Destination stream.</param>
    /// <param name="options">CSV syntax and output policy.</param>
    /// <param name="encoding">Output encoding, including its preamble policy.</param>
    /// <param name="cancellationToken">Cancels output.</param>
    /// <returns>Number of records written.</returns>
    public static async ValueTask<long> WriteAsync(IAsyncEnumerable<string?[]> rows, Stream stream, CsvOptions options, Encoding encoding, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(encoding);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(options);
        await using var writer = new StreamWriter(stream, encoding, BufferSize, leaveOpen: true);
        var count = await WriteAsync(rows, writer, options, cancellationToken).ConfigureAwait(false);
        await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
        return count;
    }

    /// <summary>Writes SQL scalars using COPY formatting, leaving the destination open.</summary>
    /// <param name="rows">Ordered SQL scalar values.</param>
    /// <param name="stream">Destination.</param>
    /// <param name="options">CSV output policy.</param>
    /// <param name="encoding">Output encoding and preamble policy.</param>
    /// <param name="dateFormat">SQL date layout or null for canonical text.</param>
    /// <param name="timestampFormat">SQL timestamp layout or null for canonical text.</param>
    /// <param name="cancellationToken">Cancels formatting and output.</param>
    /// <returns>Number of written records.</returns>
    public static ValueTask<long> WriteValuesAsync(
        IAsyncEnumerable<object?[]> rows,
        Stream stream,
        CsvOptions options,
        Encoding encoding,
        string? dateFormat,
        string? timestampFormat,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (dateFormat is not null)
        {
            _ = new SqlDateLayout(dateFormat);
        }

        if (timestampFormat is not null)
        {
            _ = new SqlDateLayout(timestampFormat);
        }

        return WriteAsync(Records(), stream, options, encoding, cancellationToken);

        async IAsyncEnumerable<string?[]> Records()
        {
            await foreach (var row in rows.WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                var fields = new string?[row.Length];
                for (var index = 0; index < row.Length; index++)
                {
                    fields[index] = SqlTransferFiles.CsvField(row[index], "value", dateFormat, timestampFormat);
                }

                yield return fields;
            }
        }
    }
}
