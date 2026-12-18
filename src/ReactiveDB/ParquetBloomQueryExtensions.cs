// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>SQL projections over Bloom probes on caller streams.</summary>
public static class ParquetBloomQueryExtensions
{
    /// <summary>Row group column name.</summary>
    private const string RowGroupColumn = "row_group_id";

    /// <summary>Membership column name.</summary>
    private const string MembershipColumn = "might_contain";

    /// <summary>Matches the stream table function while preserving quoted tokens.</summary>
    private static readonly Regex TablePattern = new(
        "'(''|[^'])*'|\"(\"\"|[^\"])*\"|\\bparquet_bloom_probe\\s*\\(\\s*'input'\\s*\\)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Caller stream extensions.</summary>
    /// <param name="source">Caller-owned seekable stream.</param>
    extension(Stream source)
    {
        /// <summary>Queries parquet_bloom_probe('input') with row_group_id and might_contain columns.</summary>
        /// <param name="sql">SQL projection over the stream function.</param>
        /// <param name="schemaPath">Exact schema path.</param>
        /// <param name="physicalValue">Physical probe bytes.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>Projected rows.</returns>
        /// <exception cref="ArgumentNullException">SQL is null.</exception>
        /// <exception cref="FormatException">The table function is absent.</exception>
        public IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QueryBloomProbeAsync(string sql, IReadOnlyList<string> schemaPath, byte[] physicalValue, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(sql);
            var bound = TablePattern.Replace(sql, static match => match.Value[0] is '\'' or '"' ? match.Value : "input");
            if (bound == sql)
            {
                throw new FormatException("Query must reference parquet_bloom_probe('input').");
            }

            var columns = new Dictionary<string, Func<IReadOnlyDictionary<string, object?>, object?>>(StringComparer.OrdinalIgnoreCase)
            {
                [RowGroupColumn] = static row => row[RowGroupColumn],
                [MembershipColumn] = static row => row[MembershipColumn],
            };
            return source.ReadBloomProbeRowsAsync(schemaPath, physicalValue, cancellationToken).QuerySql(bound, columns, cancellationToken);
        }

        /// <summary>Materializes probe results as query rows.</summary>
        /// <param name="schemaPath">Schema path.</param>
        /// <param name="physicalValue">Probe bytes.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>Probe rows.</returns>
        internal async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadBloomProbeRowsAsync(
            IReadOnlyList<string> schemaPath,
            byte[] physicalValue,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            var probes = await Parquet.ProbeBloomFiltersAsync(source, schemaPath, physicalValue, cancellationToken).ConfigureAwait(false);
            for (var index = 0; index < probes.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return new Dictionary<string, object?> { [RowGroupColumn] = index, [MembershipColumn] = probes[index] };
            }
        }
    }
}
