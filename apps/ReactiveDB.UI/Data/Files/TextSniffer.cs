// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Files;

/// <summary>Finds the encoding, delimiter and header of a text file from its beginning.</summary>
internal static class TextSniffer
{
    /// <summary>Share of evenly split lines from which plain text counts as a table.</summary>
    private const double TableShare = 0.8;

    /// <summary>Possible delimiters. When several fit equally well, the first one wins, because commas also occur inside numbers.</summary>
    private static readonly char[] Delimiters = ['\t', ';', '|', ','];

    /// <summary>Examines a file.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    /// <returns>Suitable options.</returns>
    internal static async Task<DetectedText> DetectAsync(string path, CancellationToken cancellationToken)
    {
        var (text, encoding) = await TextHead.ReadAsync(path, cancellationToken).ConfigureAwait(false);
        var (delimiter, share) = Delimiter(text);
        var isTable = share >= TableShare;
        if (!isTable && FileCompression.DataExtension(path).Equals(".txt", StringComparison.OrdinalIgnoreCase))
        {
            // Prose is read line by line, with a delimiter that it does not contain.
            var unused = Array.Find(Delimiters, candidate => !text.Contains(candidate, StringComparison.Ordinal));
            return new(new() { Encoding = encoding, Delimiter = unused is default(char) ? Delimiters[0] : unused, HasHeader = false }, false);
        }

        var options = new TextOptions { Encoding = encoding, Delimiter = delimiter };
        return new(options with { HasHeader = await TextHeader.ExistsAsync(text, options, cancellationToken).ConfigureAwait(false) }, isTable);
    }

    /// <summary>Finds the delimiter that splits most lines into the same number of fields.</summary>
    /// <param name="text">Complete lines.</param>
    /// <returns>The delimiter and the share of lines that it splits evenly. A comma with no share means that no line has several fields.</returns>
    internal static (char Delimiter, double Share) Delimiter(string text)
    {
        var best = ',';
        var bestShare = 0.0;
        foreach (var candidate in Delimiters)
        {
            var share = new FieldCounter(candidate, TextHead.Lines).Measure(text);
            if (share <= bestShare)
            {
                continue;
            }

            best = candidate;
            bestShare = share;
        }

        return (best, bestShare);
    }
}
