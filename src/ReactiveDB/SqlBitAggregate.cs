// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reduces integral or packed SQL values using bitwise operations.</summary>
internal sealed class SqlBitAggregate
{
    /// <summary>Current reduced value.</summary>
    private Int128 _value;

    /// <summary>Owned packed accumulator, when reducing bit strings.</summary>
    private byte[]? _bytes;

    /// <summary>Original or promoted numeric type.</summary>
    private object _sample;

    /// <summary>Initializes a new instance of the <see cref="SqlBitAggregate"/> class.</summary>
    /// <param name="value">First accepted value.</param>
    internal SqlBitAggregate(object value)
    {
        if (value is not BitString)
        {
            _value = SqlBits.Integer(value);
        }

        _sample = value;
    }

    /// <summary>Gets the final value in its promoted type.</summary>
    internal object Result
    {
        get
        {
            if (_sample is not BitString bits)
            {
                return SqlBits.Box(_value, _sample);
            }

            if (_bytes is not null)
            {
                // Transfer the accumulator to the immutable snapshot. A subsequent update will copy it.
                _sample = new BitString(_bytes, bits.Length);
                _bytes = null;
            }

            return _sample;
        }
    }

    /// <summary>Recognizes supported operations.</summary>
    /// <param name="operation">Uppercase operation.</param>
    /// <returns>Whether the operation is a bit reduction.</returns>
    internal static bool Supports(string operation) => operation is "BIT_AND" or "BIT_OR" or "BIT_XOR";

    /// <summary>Adds a non-null value to the current aggregate.</summary>
    /// <param name="value">New input.</param>
    /// <param name="operation">Requested bit operation.</param>
    /// <exception cref="FormatException">An input is not integral.</exception>
    internal void Add(object value, string operation)
    {
        if (_sample is BitString packed)
        {
            if (value is not BitString bits || bits.Length != packed.Length)
            {
                throw new FormatException("Bit aggregates require bit strings of equal length.");
            }

            BitString.CombineInto(_bytes ??= packed.ToByteArray(), bits.Bytes, operation switch
            {
                "BIT_AND" => "&",
                "BIT_OR" => "|",
                _ => "XOR",
            });
            return;
        }

        if (value is BitString)
        {
            throw new FormatException("Bit aggregates cannot mix integers and bit strings.");
        }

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
