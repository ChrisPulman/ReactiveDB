// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Binds postfix operators and explicit text collations.</summary>
internal sealed partial class SqlExpression<T>
{
    /// <summary>Applies postfix type conversions in written order.</summary>
    /// <returns>Converted scalar.</returns>
    private Func<T, object?> Factor()
    {
        var value = Primary();
        while (HasPostfix())
        {
            ConsumeTerm();

            if (_current == ".")
            {
                value = FieldAccess(value);
                continue;
            }

            if (Is("COLLATE"))
            {
                value = Collate(value);
                continue;
            }

            if (Is("AT"))
            {
                Advance();
                Require("TIME");
                Require("ZONE");
                value = SqlTimezone.Bind([Primary(), value]);
                continue;
            }

            if (_current == "!")
            {
                var operand = value;
                Advance();
                value = SqlProjectionReader<T>.Bind(row => SqlIntegerMath.Factorial(operand(row)), SqlIntegerMath.ResultType("FACTORIAL", [operand]));
                continue;
            }

            var index = _current == "[";
            Advance();
            if (index)
            {
                value = Subscript(value);
                continue;
            }

            value = Cast(value, false);
        }

        return value;
    }

    /// <summary>Checks whether another postfix operator follows the current scalar.</summary>
    /// <returns>Whether to keep binding postfix operations.</returns>
    private bool HasPostfix() => _current is "::" or "[" or "!" or "." || Is("AT") || Is("COLLATE");

    /// <summary>Extracts one named field, preserving subsequent path segments for the next postfix step.</summary>
    /// <param name="source">Structure reader.</param>
    /// <returns>Field reader.</returns>
    private Func<T, object?> FieldAccess(Func<T, object?> source)
    {
        Advance();
        var separator = _current.IndexOf('.');
        if (!_current.StartsWith('"') && separator > 0)
        {
            _offset -= _current.Length - separator;
            _current = _current[..separator];
        }

        var field = _current.StartsWith('"') ? LiteralField() : SqlStruct.Name(_current);
        Advance();
        if (source.Target is SqlStructReader<T> record)
        {
            return SqlCollatedReader<T>.Inherit(row => SqlStruct.Extract(source(row), field), record.FieldPolicy(field));
        }

        var input = SqlCollatedCall.Reject("Field access", source);
        return row => SqlStruct.Extract(input(row), field);
    }

    /// <summary>Binds an explicit comparison policy to a raw text accessor.</summary>
    /// <param name="value">Unmodified text accessor.</param>
    /// <returns>Accessor carrying comparison metadata.</returns>
    /// <exception cref="FormatException">A collation name is missing.</exception>
    private Func<T, object?> Collate(Func<T, object?> value)
    {
        Advance();
        if (_current.Length == 0)
        {
            throw new FormatException("Expected a collation name.");
        }

        var collation = SqlCollation.Parse(_current);
        Advance();
        return new SqlCollatedReader<T>(value, collation).Read;
    }
}
