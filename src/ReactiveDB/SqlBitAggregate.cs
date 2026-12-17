// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reduces integral SQL values using bitwise operations.</summary>
internal sealed class SqlBitAggregate
{
    /// <summary>Current reduced value.</summary>
    private Int128 _value;

    /// <summary>Original or promoted numeric type.</summary>
    private object _sample;

    /// <summary>Initializes a new instance of the <see cref="SqlBitAggregate"/> class.</summary>
    /// <param name="value">First accepted integer.</param>
    internal SqlBitAggregate(object value)
    {
        _value = SqlBits.Integer(value);
        _sample = value;
    }

    /// <summary>Gets the final value in its promoted type.</summary>
    internal object Result => SqlBits.Box(_value, _sample);

    /// <summary>Recognizes supported operations.</summary>
    /// <param name="operation">Uppercase operation.</param>
    /// <returns>Whether the operation is a bit reduction.</returns>
    internal static bool Supports(string operation) => operation is "BIT_AND" or "BIT_OR" or "BIT_XOR";

    /// <summary>Adds a non-null integer to the current aggregate.</summary>
    /// <param name="value">New integer.</param>
    /// <param name="operation">Requested bit operation.</param>
    /// <exception cref="FormatException">An input is not integral.</exception>
    internal void Add(object value, string operation)
    {
        var right = SqlBits.Integer(value);
        _value = operation switch
        {
            "BIT_AND" => _value & right,
            "BIT_OR" => _value | right,
            _ => _value ^ right,
        };
        if (_sample.GetType() != value.GetType())
        {
            _sample = SqlBits.Promote(_value, _sample, value);
        }
    }
}
