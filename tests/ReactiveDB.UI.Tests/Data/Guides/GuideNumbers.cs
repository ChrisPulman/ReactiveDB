// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.UI.Tests.Data.Guides;

/// <summary>Compares numbers of different sources.</summary>
internal static class GuideNumbers
{
    /// <summary>Decimals that every source calculates in the same way.</summary>
    private const int Decimals = 4;

    /// <summary>Writes a number with at most four decimals.</summary>
    /// <param name="text">Value.</param>
    /// <returns>The shortened number, or the text itself when it is not a number.</returns>
    internal static string Shorten(string text) => decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
        ? Math.Round(number, Decimals).ToString("0.####", CultureInfo.InvariantCulture)
        : text;
}
