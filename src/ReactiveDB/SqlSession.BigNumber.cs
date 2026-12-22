// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Big number precision settings owned by one database handle.</summary>
internal sealed partial class SqlSession
{
    /// <summary>Recognizes complete big number limit commands.</summary>
    private static readonly Regex BigNumberStatement = new(
        @"\A\s*(?:SET\s+bignum_max_digits\s*(?:=|TO\b)\s*(?<digits>[0-9]+)|(?<reset>RESET)\s+bignum_max_digits)\s*;?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Optional precision override for this handle.</summary>
    private SqlBigNumberLimit? _bigNumberLimit;

    /// <summary>Gets the current precision override, or null for the default.</summary>
    internal SqlBigNumberLimit? BigNumberLimit => Volatile.Read(ref _bigNumberLimit);

    /// <summary>Applies a big number precision setting.</summary>
    /// <param name="sql">Complete statement text.</param>
    /// <returns>Whether the statement set or reset the precision.</returns>
    /// <exception cref="FormatException">The precision setting is malformed or outside its range.</exception>
    private bool TryApplyBigNumber(string sql)
    {
        var match = BigNumberStatement.Match(SqlComments.Normalize(sql));
        if (!match.Success)
        {
            return false;
        }

        if (match.Groups["reset"].Success)
        {
            Volatile.Write(ref _bigNumberLimit, null);
            return true;
        }

        if (!int.TryParse(match.Groups["digits"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var digits)
            || digits is < 1 or > SqlBigNumber.MaximumDigits)
        {
            throw new FormatException("bignum_max_digits requires an integer between 1 and 100000.");
        }

        Volatile.Write(ref _bigNumberLimit, digits == SqlBigNumber.MaximumDigits ? null : new SqlBigNumberLimit(digits));
        return true;
    }
}
