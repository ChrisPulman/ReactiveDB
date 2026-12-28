// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Binds logical type constructors.</summary>
internal sealed partial class SqlExpression<T>
{
    /// <summary>Consumes a character length annotation without restricting the converted text.</summary>
    /// <param name="name">Scalar cast target.</param>
    /// <returns>Bound scalar converter.</returns>
    /// <exception cref="FormatException">The length annotation is invalid.</exception>
    private Func<object, object?> CharacterOrScalarType(string name)
    {
        if (_current == "(" && SqlColumn.SupportsCharacterLength(name))
        {
            Advance();
            if (Dimension() == 0)
            {
                throw new FormatException("Expected a positive character length.");
            }

            Require(")");
        }

        return SqlCast.Resolve(name);
    }

    /// <summary>Reads a logical type constructor.</summary>
    /// <returns>Type-valued reader.</returns>
    private Func<T, object?> MakeType()
    {
        Advance();
        var readers = new List<Func<T, object?>> { Value() };
        var names = new List<string>();
        while (_current == ",")
        {
            Advance();
            if (text.AsSpan(_offset).TrimStart().StartsWith(":="))
            {
                names.Add(_current.StartsWith('"') ? SqlIdentifier.Decode(_current) : SqlStruct.Name(_current));
                Advance();
                Require(":");
                Require("=");
            }

            readers.Add(Value());
        }

        Require(")");
        return SqlStaticType.Attach<T>(Read, "TYPE");

        object? Read(T row)
        {
            var values = new object?[readers.Count];
            for (var index = 0; index < readers.Count; index++)
            {
                values[index] = readers[index](row);
            }

            return SqlMakeType.Create(values, names);
        }
    }
}
