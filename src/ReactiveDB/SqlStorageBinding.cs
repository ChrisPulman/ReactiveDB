// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Resolves storage metadata arguments without interpreting them as SQL.</summary>
internal static class SqlStorageBinding
{
    /// <summary>Accepts ordinary or escaped object identifiers without interpreting SQL expressions.</summary>
    private const string Part = """(?:[\p{L}_][\p{L}\p{Nd}_]*|"(?:[^"]|"")+")""";

    /// <summary>At most one catalog, schema and relation.</summary>
    private static readonly Regex Identifier = new(
        $@"\A\s*(?<first>{Part})\s*(?:\.\s*(?<second>{Part})\s*(?:\.\s*(?<third>{Part})\s*)?)?\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Resolves a qualified table name to its storage metadata.</summary>
    /// <param name="name">Decoded object argument.</param>
    /// <param name="detailed">Whether detailed metadata is requested.</param>
    /// <param name="resolve">Source resolver.</param>
    /// <returns>The storage metadata source.</returns>
    /// <exception cref="FormatException">The argument is not a valid object identifier.</exception>
    internal static ISqlSource Resolve(string name, bool detailed, Func<string, ISqlSource> resolve)
    {
        var match = Identifier.Match(name.TrimEnd());
        if (!match.Success)
        {
            throw new FormatException("Expected one to three identifier components.");
        }

        var parts = new List<string> { SqlQuotedNames.Encode(SqlIdentifier.Decode(match.Groups["first"].Value)) };
        if (match.Groups["second"].Success)
        {
            parts.Add(SqlQuotedNames.Encode(SqlIdentifier.Decode(match.Groups["second"].Value)));
        }

        if (match.Groups["third"].Success)
        {
            parts.Add(SqlQuotedNames.Encode(SqlIdentifier.Decode(match.Groups["third"].Value)));
        }

        var table = ((SqlInformation)resolve("information_schema.tables")).StorageTable(parts);
        return new SqlStorageColumns(table, detailed);
    }
}
