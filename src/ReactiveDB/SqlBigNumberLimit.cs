// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Immutable decimal budget captured by one SQL statement.</summary>
internal sealed class SqlBigNumberLimit
{
    /// <summary>Exclusive magnitude computed once per setting change.</summary>
    private readonly BigInteger _exclusive;

    /// <summary>Initializes a new instance of the <see cref="SqlBigNumberLimit"/> class.</summary>
    /// <param name="digits">Validated maximum decimal length.</param>
    internal SqlBigNumberLimit(int digits)
    {
        const int radix = 10;
        Digits = digits;
        _exclusive = BigInteger.Pow(radix, digits);
        Bits = _exclusive.GetBitLength();
    }

    /// <summary>Gets the budget in force during binding and evaluation.</summary>
    internal static SqlBigNumberLimit? Active => SqlStatementLimits.Active.BigNumber;

    /// <summary>Gets the maximum decimal length.</summary>
    internal int Digits { get; }

    /// <summary>Gets the bit length of the first excluded magnitude.</summary>
    internal long Bits { get; }

    /// <summary>Checks the exact magnitude without conversion to text.</summary>
    /// <param name="value">Computed integer.</param>
    /// <returns>Whether the value fits.</returns>
    internal bool Fits(BigInteger value) => BigInteger.Abs(value) < _exclusive;
}
