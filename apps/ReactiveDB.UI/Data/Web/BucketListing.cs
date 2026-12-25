// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Text;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Web;

/// <summary>Files of a bucket that match a pattern.</summary>
/// <param name="Place">Bucket and folder.</param>
/// <param name="Files">Files that can be opened, in the order of their names.</param>
/// <param name="Others">Number of matching files whose format cannot be opened.</param>
/// <param name="IsCut">Whether there can be more files than were read.</param>
internal sealed record BucketListing(BucketAddress Place, IReadOnlyList<BucketFile> Files, long Others, bool IsCut)
{
    /// <summary>Most files that are listed.</summary>
    internal const int MaximumFiles = 10_000;

    /// <summary>Files up to which all of them start checked.</summary>
    internal const int FewFiles = 100;

    /// <summary>Most requests, each for up to 1,000 names.</summary>
    internal const int MaximumPages = 1000;

    /// <summary>Formats that can be opened.</summary>
    private const string Formats = "CSV, JSON, Parquet, ORC, Avro, Arrow, Excel and database files can.";

    /// <summary>Characters with a meaning in patterns.</summary>
    private static readonly SearchValues<char> Special = SearchValues.Create(@"\*?[]");

    /// <summary>Reads the names of files page by page.</summary>
    /// <param name="place">Bucket and folder.</param>
    /// <param name="pattern">Pattern for the names after the folder.</param>
    /// <param name="progress">Receives the number of files.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>The files.</returns>
    /// <exception cref="InputException">The bucket cannot be listed, or no file matches.</exception>
    internal static async Task<BucketListing> ReadAsync(BucketAddress place, string pattern, IProgress<WorkProgress> progress, CancellationToken cancellationToken)
    {
        var pages = new BucketPages(place.Bucket, place.Prefix + Literal(pattern));
        var files = new List<BucketFile>();
        long others = 0;
        try
        {
            var entries = HttpObject.ListS3Async((next, _) => ValueTask.FromResult(pages.Next(next)), Complete(place.Prefix, pattern), MaximumPages + 1, cancellationToken);
            await foreach (var entry in entries.ConfigureAwait(false))
            {
                if (files.Count == MaximumFiles)
                {
                    return new(place, files, others, true);
                }

                progress.Report(new($"{StatusText.Count(files.Count, "file")} found"));
                if (entry.Key.EndsWith('/'))
                {
                    // Storage consoles mark an empty folder with such an object.
                    continue;
                }

                if (WebFormats.CanOpen(entry.Key))
                {
                    files.Add(new(entry, entry.Key[place.Prefix.Length..]));
                }
                else
                {
                    others++;
                }
            }
        }
        catch (InvalidDataException) when (pages.IsLimited)
        {
            // The names that were read until then are complete.
        }
        catch (InvalidDataException)
        {
            throw new InputException(await WebTrouble.OfBucketAsync(place.Bucket, pages.Latest, cancellationToken).ConfigureAwait(false));
        }
        catch (ArgumentException)
        {
            throw new InputException("This name pattern cannot be used. Write * for any characters and ? for a single one, such as *.parquet.");
        }

        return files.Count == 0 ? throw new InputException(Nothing(place, pattern, others, pages.IsLimited)) : new(place, files, others, pages.IsLimited);
    }

    /// <summary>Creates a pattern for complete names.</summary>
    /// <param name="prefix">Text with which every name starts.</param>
    /// <param name="pattern">Pattern of the user.</param>
    /// <returns>The pattern, in which the characters of the prefix have no special meaning.</returns>
    private static string Complete(string prefix, string pattern)
    {
        var text = new StringBuilder(prefix.Length + pattern.Length);
        foreach (var character in prefix)
        {
            _ = Special.Contains(character) ? text.Append('\\').Append(character) : text.Append(character);
        }

        return text.Append(pattern).ToString();
    }

    /// <summary>Finds the part of a pattern that every matching name starts with, so that the server sends fewer names.</summary>
    /// <param name="pattern">Pattern of the user.</param>
    /// <returns>Text before the first character with a special meaning.</returns>
    private static string Literal(string pattern)
    {
        var end = pattern.AsSpan().IndexOfAny(Special);
        return end < 0 ? pattern : pattern[..end];
    }

    /// <summary>Explains an empty list.</summary>
    /// <param name="place">Bucket and folder.</param>
    /// <param name="pattern">Pattern of the user.</param>
    /// <param name="others">Matching files with other formats.</param>
    /// <param name="isLimited">Whether not all names were read.</param>
    /// <returns>Sentences for the user.</returns>
    private static string Nothing(BucketAddress place, string pattern, long others, bool isLimited)
    {
        if (isLimited)
        {
            return $"None of the first {MaximumPages * BucketPages.PageSize:N0} names matches {pattern}. Enter a folder, so that fewer names are searched.";
        }

        var where = place.Prefix.Length == 0 ? "in this bucket" : $"in the folder {place.Prefix}";
        return others == 0
            ? $"There is no file {where} that matches {pattern}. Upper and lower case letters are different here."
            : $"{StatusText.Count(others, "file")} {where} {(others == 1 ? "matches" : "match")} {pattern}, but the format cannot be opened. {Formats}";
    }
}
