// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Discovers CSV settings through the same bounded detector used by rooted file queries.</summary>
public static class CsvSniffExtensions
{
    /// <summary>Caller-owned UTF-8 stream operations.</summary>
    /// <param name="stream">Input consumed through the configured schema sample. The stream remains open.</param>
    extension(Stream stream)
    {
        /// <summary>Discovers a CSV dialect and ordered schema without executing a query.</summary>
        /// <param name="readerArguments">SQL reader arguments, starting with a quoted path used in the emitted invocation. Named options constrain inference independently.</param>
        /// <param name="cancellationToken">Sampling cancellation.</param>
        /// <returns>The selected settings and a reader invocation suitable for QueryFilesSqlAsync.</returns>
        /// <remarks>Ties prefer comma, semicolon, tab, pipe; then double quote, single quote; then doubled quotes, backslash escaping.</remarks>
        public ValueTask<CsvSniffResult> SniffCsvAsync(string readerArguments, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(stream);
            ArgumentNullException.ThrowIfNull(readerArguments);
            return SqlFileCsv.SniffAsync(stream, readerArguments, cancellationToken);
        }
    }
}
