// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;
using System.Globalization;
using System.Text;
using Npgsql;

namespace ReactiveDB.UI.Data;

/// <summary>Sends rows to PostgreSQL with COPY. The server reads the text of each value with the type of its column, so that nothing is rounded on the way.</summary>
internal static class CopyWriter
{
    /// <summary>Characters collected before they are sent.</summary>
    private const int BlockSize = 1 << 16;

    /// <summary>Adds rows.</summary>
    /// <param name="connection">Connection with an open transaction.</param>
    /// <param name="sql">COPY statement in text form.</param>
    /// <param name="source">Rows, positioned on the first one.</param>
    /// <param name="progress">Receives the number of rows sent so far.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>The number of rows.</returns>
    internal static async ValueTask<long> WriteAsync(
        ProviderConnection connection,
        string sql,
        IAsyncEnumerator<object?[]> source,
        IProgress<long> progress,
        CancellationToken cancellationToken)
    {
        NpgsqlCopyTextWriter? writer = null;
        try
        {
            writer = await connection.CopyAsync(sql, cancellationToken).ConfigureAwait(false);
            var stored = await SendAsync(writer, source, progress, cancellationToken).ConfigureAwait(false);

            // Disposing ends the statement and reports values that the server refused.
            await writer.DisposeAsync().ConfigureAwait(false);
            return stored;
        }
        catch (Exception error)
        {
            if (writer is not null)
            {
                await AbortAsync(writer).ConfigureAwait(false);
            }

            if (ProviderFault.Translate(error, cancellationToken) is { } replacement)
            {
                throw replacement;
            }

            throw;
        }
    }

    /// <summary>Appends one value in the text form of COPY.</summary>
    /// <param name="text">Destination.</param>
    /// <param name="value">Portable value, or null.</param>
    internal static void Append(StringBuilder text, object? value)
    {
        switch (value)
        {
            case null:
            {
                _ = text.Append(@"\N");
                break;
            }

            case string or IEnumerable<object?>:
            {
                AppendEscaped(text, CellText.Format(value));
                break;
            }

            case byte[] bytes:
            {
                _ = text.Append(@"\\x").Append(Convert.ToHexStringLower(bytes));
                break;
            }

            default:
            {
                _ = text.Append(Format(value));
                break;
            }
        }
    }

    /// <summary>Sends every row.</summary>
    /// <param name="writer">Open statement.</param>
    /// <param name="source">Rows, positioned on the first one.</param>
    /// <param name="progress">Receives the number of rows sent so far.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>The number of rows.</returns>
    private static async ValueTask<long> SendAsync(NpgsqlCopyTextWriter writer, IAsyncEnumerator<object?[]> source, IProgress<long> progress, CancellationToken cancellationToken)
    {
        var block = new StringBuilder();
        long stored = 0;
        var hasRow = true;
        while (hasRow)
        {
            while (hasRow && block.Length < BlockSize)
            {
                AppendRow(block, source.Current);
                stored++;
                hasRow = await source.MoveNextAsync().ConfigureAwait(false);
            }

            await writer.WriteAsync(block, cancellationToken).ConfigureAwait(false);
            _ = block.Clear();
            progress.Report(stored);
        }

        return stored;
    }

    /// <summary>Undoes an unfinished statement, so that the connection can be used again.</summary>
    /// <param name="writer">Open statement.</param>
    /// <returns>Completion of the attempt.</returns>
    private static async ValueTask AbortAsync(NpgsqlCopyTextWriter writer)
    {
        try
        {
            await writer.CancelAsync().ConfigureAwait(false);
            await writer.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception error) when (error is DbException or InvalidOperationException or OperationCanceledException or IOException)
        {
            // The statement had already ended with the failure that is being reported.
            _ = error;
        }
    }

    /// <summary>Appends one line.</summary>
    /// <param name="text">Destination.</param>
    /// <param name="row">Typed row.</param>
    private static void AppendRow(StringBuilder text, object?[] row)
    {
        for (var index = 0; index < row.Length; index++)
        {
            if (index != 0)
            {
                _ = text.Append('\t');
            }

            Append(text, row[index]);
        }

        _ = text.Append('\n');
    }

    /// <summary>Appends text, marking the characters that separate values and rows.</summary>
    /// <param name="text">Destination.</param>
    /// <param name="value">Text value.</param>
    private static void AppendEscaped(StringBuilder text, string value)
    {
        foreach (var character in value)
        {
            _ = character switch
            {
                '\\' => text.Append(@"\\"),
                '\n' => text.Append(@"\n"),
                '\r' => text.Append(@"\r"),
                '\t' => text.Append(@"\t"),
                _ => text.Append(character),
            };
        }
    }

    /// <summary>Formats a value without special characters. Times keep microseconds, because the server would round a longer fraction.</summary>
    /// <param name="value">Portable value.</param>
    /// <returns>Text that the server reads exactly.</returns>
    private static string Format(object value) => value switch
    {
        TimeOnly time => time.ToString("HH:mm:ss.ffffff", CultureInfo.InvariantCulture),
        DateTime time => time.ToString("yyyy-MM-dd HH:mm:ss.ffffff", CultureInfo.InvariantCulture),
        DateTimeOffset time => time.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss.ffffff+00", CultureInfo.InvariantCulture),
        _ => CellText.Format(value),
    };
}
