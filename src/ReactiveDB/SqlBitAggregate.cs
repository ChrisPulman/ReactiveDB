// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Reduces integral or packed SQL values using bitwise operations.</summary>
internal sealed class SqlBitAggregate
{
    /// <summary>Current reduced value.</summary>
    private Int128 _value;

    /// <summary>Unboxed accumulator for homogeneous unsigned wide values.</summary>
    private UInt128 _unsignedValue;

    /// <summary>Unboxed arbitrary precision accumulator.</summary>
    private BigInteger _bigValue;

    /// <summary>Owned packed accumulator, when reducing bit strings.</summary>
    private byte[]? _bytes;

    /// <summary>Original or promoted numeric type.</summary>
    private object _sample;

    /// <summary>Initializes a new instance of the <see cref="SqlBitAggregate"/> class.</summary>
    /// <param name="value">First accepted value.</param>
    internal SqlBitAggregate(object value)
    {
        if (value is UInt128 unsigned)
        {
            _unsignedValue = unsigned;
        }
        else if (value is BigInteger integer)
        {
            _bigValue = integer;
        }
        else if (value is not BitString)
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
            if (_sample is UInt128)
            {
                return _unsignedValue;
            }

            if (_sample is BigInteger)
            {
                return _bigValue;
            }

            return _sample is BitString bits ? PackedResult(bits) : SqlBits.Box(_value, _sample);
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
            AddPacked(packed, value, operation);
            return;
        }

        if (value is BitString)
        {
            throw new FormatException("Bit aggregates cannot mix integers and bit strings.");
        }

        if (_sample is UInt128 && value is UInt128 unsigned)
        {
            _unsignedValue = operation switch
            {
                "BIT_AND" => _unsignedValue & unsigned,
                "BIT_OR" => _unsignedValue | unsigned,
                _ => _unsignedValue ^ unsigned,
            };
            return;
        }

        if (_sample is UInt128 or BigInteger || value is UInt128 or BigInteger)
        {
            AddExtended(value, operation);
            return;
        }

        AddOrdinary(value, operation);
    }

    /// <summary>Transfers packed storage into an immutable result.</summary>
    /// <param name="bits">Current packed sample.</param>
    /// <returns>The packed result.</returns>
    private object PackedResult(BitString bits)
    {
        if (_bytes is not null)
        {
            _sample = new BitString(_bytes, bits.Length);
            _bytes = null;
        }

        return _sample;
    }

    /// <summary>Combines a packed input.</summary>
    /// <param name="packed">Current sample.</param>
    /// <param name="value">New input.</param>
    /// <param name="operation">Reduction operation.</param>
    /// <exception cref="FormatException">Incompatible bit string.</exception>
    private void AddPacked(BitString packed, object value, string operation)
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
    }

    /// <summary>Combines an ordinary integer input.</summary>
    /// <param name="value">New input.</param>
    /// <param name="operation">Reduction operation.</param>
    private void AddOrdinary(object value, string operation)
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

    /// <summary>Combines an extended integer input.</summary>
    /// <param name="value">New input.</param>
    /// <param name="operation">Reduction operation.</param>
    private void AddExtended(object value, string operation)
    {
        if (_sample is BigInteger && value is BigInteger integer)
        {
            _bigValue = SqlBigNumber.Checked(operation switch
            {
                "BIT_AND" => _bigValue & integer,
                "BIT_OR" => _bigValue | integer,
                _ => _bigValue ^ integer,
            });
            return;
        }

        var reduced = SqlBits.Binary(Result, value, operation switch
        {
            "BIT_AND" => "&",
            "BIT_OR" => "|",
            _ => "XOR",
        })!;
        _sample = reduced;
        if (reduced is UInt128 wide)
        {
            _unsignedValue = wide;
        }
        else
        {
            _bigValue = (BigInteger)reduced;
        }
    }
}
