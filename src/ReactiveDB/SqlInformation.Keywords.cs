// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Keyword metadata from the SQL lexical recognizer.</summary>
internal sealed partial class SqlInformation
{
    /// <summary>Fields exposed by the keyword catalog.</summary>
    private static readonly SqlMetadata KeywordsMetadata = new("keyword_name keyword_category");

    /// <summary>Enumerates the actual lexical keyword vocabulary in ordinal order.</summary>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Recognized words and their lexical category.</returns>
    private static IEnumerable<object?[]> KeywordsRows(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var words = new List<string>(SqlTokenize.RecognizedKeywords);
        words.Sort(StringComparer.Ordinal);
        foreach (var word in words)
        {
            token.ThrowIfCancellationRequested();
            yield return [word, "KEYWORD"];
        }
    }
}
