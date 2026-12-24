// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace ReactiveDB;

/// <summary>Applies the original Porter stemming algorithm to lowercase ASCII words.</summary>
internal static partial class FullTextPorter
{
    /// <summary>Maximum temporary character count stored on the stack.</summary>
    private const int StackLimit = 256;

    /// <summary>Stems an eligible word and preserves the original instance when unchanged.</summary>
    /// <param name="word">Normalized token.</param>
    /// <returns>The stem or the original token.</returns>
    internal static string Stem(string word)
    {
        const int minimumLength = 3;
        if (word.Length < minimumLength)
        {
            return word;
        }

        foreach (var character in word)
        {
            if (character is < 'a' or > 'z')
            {
                return word;
            }
        }

        char[]? rented = null;
        Span<char> storage = word.Length <= StackLimit
            ? stackalloc char[word.Length]
            : (rented = ArrayPool<char>.Shared.Rent(word.Length));
        try
        {
            var buffer = storage[..word.Length];
            word.AsSpan().CopyTo(buffer);
            var length = Inflect(buffer, word.Length);
            length = Derive(buffer, length);
            length = Finish(buffer, length);
            var stem = buffer[..length];
            return stem.SequenceEqual(word.AsSpan()) ? word : new string(stem);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<char>.Shared.Return(rented, clearArray: true);
            }
        }
    }

    /// <summary>Removes eligible final e and doubled l suffixes.</summary>
    /// <param name="word">Mutable token buffer.</param>
    /// <param name="length">Current token length.</param>
    /// <returns>Length after the final Porter step.</returns>
    private static int Finish(Span<char> word, int length)
    {
        const int doubleLength = 2;
        if (word[length - 1] == 'e')
        {
            var stem = word[..(length - 1)];
            var measure = Measure(stem);
            if (measure > 1 || (measure == 1 && !ShortSyllable(stem)))
            {
                length--;
            }
        }

        if (length > 1 && word[length - 1] == 'l' && word[length - doubleLength] == 'l' && Measure(word[..length]) > 1)
        {
            length--;
        }

        return length;
    }
}
