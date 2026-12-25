// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Globalization;
using System.Net;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Reads numbers whose thousands are separated, such as 1,234.50 or 1.234,50.</summary>
internal static class GroupedNumber
{
    /// <summary>Digits between two separators.</summary>
    private const int GroupSize = 3;

    /// <summary>Length of the last three parts of an address such as 192.168.100.200.</summary>
    private const int AddressLength = 12;

    /// <summary>Characters that separate thousands beside the comma and the point: spaces, also the ones that do not break a line, and apostrophes.</summary>
    private static readonly SearchValues<char> Separators = SearchValues.Create(" \u00a0\u202f'\u2019");

    /// <summary>Removes the separators between thousands.</summary>
    /// <param name="text">Trimmed text.</param>
    /// <param name="format">Signs of the culture.</param>
    /// <returns>The number with its decimal sign, or the same text when it has no separators or they are at unusual places.</returns>
    internal static string Simplify(string text, NumberFormatInfo format)
    {
        var start = text is ['-' or '+', ..] ? 1 : 0;
        var first = text.AsSpan(start).IndexOfAnyExceptInRange('0', '9') + start;
        if (first <= start || first - start > GroupSize || text[start] == '0' || !IsSeparator(text[first], format))
        {
            return text;
        }

        var sign = text.IndexOf(format.NumberDecimalSeparator, StringComparison.Ordinal);
        var end = sign < 0 ? text.Length : sign;
        return AreGroups(text.AsSpan(first, Math.Max(0, end - first))) && !IsAddress(text, end - first)
            ? $"{text[..end].Replace(text[first].ToString(), string.Empty, StringComparison.Ordinal)}{text.AsSpan(end)}"
            : text;
    }

    /// <summary>Reports whether a character separates thousands.</summary>
    /// <param name="character">Character after the first digits.</param>
    /// <param name="format">Signs of the culture.</param>
    /// <returns>Whether it does.</returns>
    private static bool IsSeparator(char character, NumberFormatInfo format) => character == format.NumberGroupSeparator[0] || Separators.Contains(character);

    /// <summary>Checks that the same separator stands before every three digits.</summary>
    /// <param name="text">Text from the first separator to the decimal sign.</param>
    /// <returns>Whether the groups are complete.</returns>
    private static bool AreGroups(ReadOnlySpan<char> text)
    {
        for (var index = 0; index < text.Length; index += GroupSize + 1)
        {
            var group = text[(index + 1)..];
            if (text[index] != text[0] || group.Length < GroupSize || group[..GroupSize].ContainsAnyExceptInRange('0', '9'))
            {
                return false;
            }
        }

        return !text.IsEmpty;
    }

    /// <summary>Recognizes network addresses, which look like a number of a country with a decimal comma when each part has three digits.</summary>
    /// <param name="text">Text.</param>
    /// <param name="length">Length of the groups.</param>
    /// <returns>Whether the text is an address.</returns>
    private static bool IsAddress(string text, int length) => length == AddressLength && IPAddress.TryParse(text, out _);
}
