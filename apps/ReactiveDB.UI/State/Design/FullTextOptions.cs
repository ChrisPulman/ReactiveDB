// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.State.Design;

/// <summary>Describes how a full-text index reads words.</summary>
/// <param name="KeepsCase">Whether capital letters matter.</param>
/// <param name="KeepsAccents">Whether accents matter.</param>
/// <param name="FindsForms">Whether an English word also finds its other forms.</param>
/// <param name="Ignored">Words that are not indexed, separated by anything that is not a letter or digit.</param>
internal sealed record FullTextOptions(bool KeepsCase, bool KeepsAccents, bool FindsForms, string Ignored)
{
    /// <summary>Gets the table whose words are not indexed, in place of <see cref="Ignored"/>, or an empty string.</summary>
    internal string IgnoredTable { get; init; } = string.Empty;

    /// <summary>Writes the options of the command.</summary>
    /// <returns>The arguments after the columns.</returns>
    internal string Write()
    {
        var analyzer = $"{(KeepsCase ? ", lower=0" : null)}{(KeepsAccents ? ", strip_accents=0" : null)}{(FindsForms ? ", stemmer='porter'" : null)}";
        if (IgnoredTable.Length != 0)
        {
            return $", overwrite=1{analyzer}, stopwords_table={SqlName.Literal(IgnoredTable)}";
        }

        var ignored = Words(Ignored);
        return $", overwrite=1{analyzer}{(ignored.Length == 0 ? null : $", stopwords='{ignored}'")}";
    }

    /// <summary>Separates words by one space, in the way in which the index separates the words of a text.</summary>
    /// <param name="text">Text with words.</param>
    /// <returns>The words.</returns>
    private static string Words(string text)
    {
        var words = new StringBuilder(text.Length);
        var isInside = false;
        foreach (var rune in text.EnumerateRunes())
        {
            var isMark = Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;
            if (!Rune.IsLetterOrDigit(rune) && !(isInside && isMark))
            {
                isInside = false;
                continue;
            }

            if (!isInside && words.Length != 0)
            {
                _ = words.Append(' ');
            }

            isInside = true;
            _ = words.Append(rune);
        }

        return words.ToString();
    }
}
