// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Binds field lists and map entries for scalar expressions.</summary>
internal sealed partial class SqlExpression<T>
{
    /// <summary>Consumes a map target with nested child declarations.</summary>
    /// <param name="input">Source selector.</param>
    /// <param name="tolerant">Whether conversion failures return null.</param>
    /// <returns>Declared conversion.</returns>
    private Func<T, object?> MapCast(Func<T, object?> input, bool tolerant)
    {
        var start = _offset - _current.Length;
        Advance();
        Require("(");
        var depth = 1;
        while (depth != 0 && _current.Length != 0)
        {
            if (_current == "(")
            {
                depth++;
            }
            else if (_current == ")")
            {
                depth--;
            }

            Advance();
        }

        var declaration = text[start..(_offset - _current.Length)].Trim();
        var column = new SqlColumn($"value {declaration}", [], []);
        object? Convert(object value)
        {
            try
            {
                return column.ConvertValue(value);
            }
            catch (FormatException) when (tolerant)
            {
                return null;
            }
        }

        return new SqlCastReader<T>(input, Convert, declaration, tolerant).Read;
    }

    /// <summary>Reads alternating map key and value expressions.</summary>
    /// <returns>A map constructor using the ordinary list coercion rules.</returns>
    private Func<T, object?> MapLiteral()
    {
        Advance();
        if (Is("}"))
        {
            Advance();
            return BindScalar("MAP", []);
        }

        var keys = new List<Func<T, object?>>();
        var values = new List<Func<T, object?>>();
        do
        {
            keys.Add(Value());
            Require(":");
            values.Add(Value());
            if (!Is(","))
            {
                break;
            }

            Advance();
        }
        while (true);

        Require("}");
        const string list = "LIST_VALUE";
        return BindScalar("MAP", [BindScalar(list, keys), BindScalar(list, values)]);
    }

    /// <summary>Decodes a field name in a struct literal.</summary>
    /// <returns>The unescaped name.</returns>
    private string LiteralField() => _current switch
    {
        [('\'' or '"') and var quote, .., _] => _current[1..^1].Replace(string.Concat(quote, quote), quote.ToString(), StringComparison.Ordinal),
        _ => SqlStruct.Name(_current),
    };

    /// <summary>Reads named struct constructor or modification fields.</summary>
    /// <param name="function">Function.</param>
    /// <returns>Constructor.</returns>
    /// <exception cref="FormatException">Invalid or duplicate fields.</exception>
    private Func<T, object?> StructPack(string function)
    {
        var literal = function == "{";
        if (!literal)
        {
            Advance();
        }

        Func<T, object?>? source = null;
        if (function is not ("STRUCT_PACK" or "UNION_VALUE" or "{"))
        {
            source = Value();
            Require(",");
        }

        return StructFields(function, literal, source);
    }

    /// <summary>Binds a field list for constructors and updates.</summary>
    /// <param name="function">Constructor or update name.</param>
    /// <param name="literal">Whether braces enclose the fields.</param>
    /// <param name="source">Existing record for an update.</param>
    /// <returns>Record reader.</returns>
    /// <exception cref="FormatException">Duplicate field name.</exception>
    private Func<T, object?> StructFields(string function, bool literal, Func<T, object?>? source)
    {
        var names = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var readers = new List<Func<T, object?>>();
        do
        {
            var name = literal ? LiteralField() : SqlStruct.Name(_current);
            if (!seen.Add(name))
            {
                throw new FormatException("Struct field names must be unique.");
            }

            names.Add(name);
            Advance();
            Require(":");
            if (!literal)
            {
                Require("=");
            }

            readers.Add(Value());
            if (_current != ",")
            {
                break;
            }

            Advance();
        }
        while (true);

        Require(literal ? "}" : ")");
        if (function == "UNION_VALUE")
        {
            return SqlUnion.Pack(names, readers);
        }

        return source is null
            ? SqlStructEdit.Pack(names, readers)
            : SqlStructEdit.Patch(source, names, readers, function == "STRUCT_INSERT");
    }
}
