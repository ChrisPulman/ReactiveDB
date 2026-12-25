// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Exposes an ordered, typed file scan to the SQL pipeline.</summary>
/// <param name="Names">Output column labels.</param>
/// <param name="Types">SQL declarations in output order.</param>
/// <param name="Rows">Rows in input file order.</param>
internal sealed record SqlFileData(string[] Names, string?[] Types, IAsyncEnumerable<object?[]> Rows) : ISqlSource
{
    /// <summary>Gets the conversions of a completed JSON discovery, or null when the reader samples the input again.</summary>
    internal Dictionary<string, JsonAutoColumn>? JsonColumns { get; init; }

    /// <inheritdoc/>
    public SqlResult Query(Match statement, SqlCatalog catalog, CancellationToken cancellationToken)
    {
        var readers = new Dictionary<string, Func<object?[], object?>>(Names.Length, StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < Names.Length; index++)
        {
            var position = index;
            readers.Add(Names[index], SqlDeclaredReader<object?[]>.Bind(row => row[position], Types[index]));
        }

        return SqlExtensions.Bind(Rows, statement, readers, cancellationToken);
    }
}
