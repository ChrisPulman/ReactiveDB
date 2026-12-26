// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB;

/// <summary>An immutable, canonical SQL logical type declaration.</summary>
[System.Diagnostics.DebuggerDisplay("{Name}")]
public sealed class SqlLogicalType : IEquatable<SqlLogicalType>
{
    /// <summary>Default temporal resolution.</summary>
    private const string Microsecond = "MICROSECOND";

    /// <summary>Temporal resolutions by canonical type name.</summary>
    private static readonly Dictionary<string, string> TemporalUnits = new(StringComparer.Ordinal)
    {
        ["TIMESTAMP_S"] = "SECOND",
        ["TIMESTAMP_MS"] = "MILLISECOND",
        ["TIMESTAMP_NS"] = "NANOSECOND",
        ["TIMESTAMP"] = Microsecond,
        ["TIMESTAMP WITH TIME ZONE"] = Microsecond,
        ["TIME"] = Microsecond,
        ["TIME WITH TIME ZONE"] = Microsecond,
    };

    /// <summary>Initializes a new instance of the <see cref="SqlLogicalType"/> class.</summary>
    /// <param name="name">Complete canonical name.</param>
    /// <param name="baseName">Root name.</param>
    /// <param name="children">Child descriptors.</param>
    /// <param name="fields">Field names.</param>
    /// <param name="precision">Decimal precision.</param>
    /// <param name="scale">Decimal scale.</param>
    /// <param name="arrayLength">Array length.</param>
    private SqlLogicalType(string name, string baseName, SqlLogicalType[] children, string[] fields, int? precision = null, int? scale = null, int? arrayLength = null)
    {
        Name = name;
        BaseName = baseName;
        Children = Array.AsReadOnly(children);
        FieldNames = Array.AsReadOnly(fields);
        Precision = precision;
        Scale = scale;
        ArrayLength = arrayLength;
    }

    /// <summary>Gets the complete canonical declaration.</summary>
    public string Name { get; }

    /// <summary>Gets the root type name, without parameters.</summary>
    public string BaseName { get; }

    /// <summary>Gets the ordered child types.</summary>
    public IReadOnlyList<SqlLogicalType> Children { get; }

    /// <summary>Gets the ordered, unescaped struct or union field names.</summary>
    public IReadOnlyList<string> FieldNames { get; }

    /// <summary>Gets decimal precision, or null for another type.</summary>
    public int? Precision { get; }

    /// <summary>Gets decimal scale, or null for another type.</summary>
    public int? Scale { get; }

    /// <summary>Gets fixed array length, or null for another type.</summary>
    public int? ArrayLength { get; }

    /// <summary>Gets the temporal resolution where applicable.</summary>
    public string? TemporalUnit => TemporalUnits.GetValueOrDefault(BaseName);

    /// <summary>Parses and validates a complete SQL type declaration.</summary>
    /// <param name="declaration">SQL declaration.</param>
    /// <returns>Immutable descriptor.</returns>
    /// <exception cref="ArgumentNullException">The declaration is null.</exception>
    /// <exception cref="FormatException">The declaration is malformed or unsupported.</exception>
    public static SqlLogicalType Parse(string declaration)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        var parser = new Parser(declaration);
        var result = parser.ReadType(0);
        parser.RequireEnd();
        return result;
    }

    /// <inheritdoc/>
    public bool Equals(SqlLogicalType? other) => other is not null && string.Equals(Name, other.Name, StringComparison.Ordinal);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is SqlLogicalType other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Name);

    /// <inheritdoc/>
    public override string ToString() => Name;

    /// <summary>Reads declarations without reflection or dynamic compilation.</summary>
    /// <param name="text">Input declaration.</param>
    private sealed class Parser(string text)
    {
        /// <summary>Maximum decimal precision.</summary>
        private const int MaximumPrecision = 38;

        /// <summary>Maximum nesting depth.</summary>
        private const int MaximumDepth = 128;

        /// <summary>Canonical scalar aliases.</summary>
        private static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
        {
            ["INT"] = "INTEGER", ["INT4"] = "INTEGER", ["SIGNED"] = "INTEGER", ["INT1"] = "TINYINT", ["INT2"] = "SMALLINT", ["SHORT"] = "SMALLINT",
            ["UINT128"] = "UHUGEINT",
            ["INT8"] = "BIGINT", ["LONG"] = "BIGINT", ["BOOL"] = "BOOLEAN", ["LOGICAL"] = "BOOLEAN", ["TEXT"] = "VARCHAR", ["STRING"] = "VARCHAR", ["BPCHAR"] = "VARCHAR",
            ["REAL"] = "FLOAT", ["FLOAT4"] = "FLOAT", ["FLOAT8"] = "DOUBLE", ["NUMERIC"] = "DECIMAL", ["DATETIME"] = "TIMESTAMP",
            ["TIMESTAMPTZ"] = "TIMESTAMP WITH TIME ZONE", ["TIMETZ"] = "TIME WITH TIME ZONE", ["BITSTRING"] = "BIT", ["BINARY"] = "BLOB", ["BYTEA"] = "BLOB", ["VARBINARY"] = "BLOB",
        };

        /// <summary>Supported canonical names.</summary>
        private static readonly HashSet<string> Names = new(
            ("INTEGER TINYINT SMALLINT BIGINT HUGEINT UHUGEINT BIGNUM UTINYINT USMALLINT UINTEGER UBIGINT BOOLEAN VARCHAR FLOAT DOUBLE DECIMAL DATE TIME "
            + "TIMESTAMP TIMESTAMP_S TIMESTAMP_MS TIMESTAMP_NS INTERVAL UUID BLOB GEOMETRY BIT JSON NULL SQLNULL VARIANT STRUCT UNION MAP TUPLE LIST TYPE").Split(' '),
            StringComparer.Ordinal);

        /// <summary>Current input position.</summary>
        private int _position;

        /// <summary>Reads one recursive declaration.</summary>
        /// <param name="depth">Nesting depth.</param>
        /// <returns>Parsed result.</returns>
        internal SqlLogicalType ReadType(int depth)
        {
            if (depth >= MaximumDepth)
            {
                throw Invalid();
            }

            var root = Canonical(ReadIdentifier());
            var result = root switch
            {
                "DECIMAL" => ReadDecimal(root),
                _ when IsNested(root) => ReadNested(root, depth),
                _ => ReadScalar(root),
            };
            while (Take('['))
            {
                var length = Take(']') ? (int?)null : ReadNumber();
                if (length.HasValue)
                {
                    if (length.Value == 0)
                    {
                        throw Invalid();
                    }

                    Require(']');
                }

                result = new($"{result.Name}[{length?.ToString(CultureInfo.InvariantCulture)}]", length.HasValue ? "ARRAY" : "LIST", [result], [], arrayLength: length);
            }

            return result;
        }

        /// <summary>Rejects trailing input.</summary>
        internal void RequireEnd()
        {
            SkipSpace();
            if (_position != text.Length)
            {
                throw Invalid();
            }
        }

        /// <summary>Identifies nested constructors.</summary>
        /// <param name="root">Root name.</param>
        /// <returns>Whether children are required.</returns>
        private static bool IsNested(string root) => root is "STRUCT" or "UNION" or "MAP" or "TUPLE" or "LIST";

        /// <summary>Validates constructor arity.</summary>
        /// <param name="root">Constructor name.</param>
        /// <param name="count">Child count.</param>
        /// <returns>Whether arity is valid.</returns>
        private static bool ValidArity(string root, int count)
        {
            const int mapArity = 2;
            return root switch { "MAP" => count == mapArity, "LIST" => count == 1, _ => true };
        }

        /// <summary>Normalizes scalar names.</summary>
        /// <param name="value">Input value.</param>
        /// <returns>Parsed result.</returns>
        private static string Canonical(string value)
        {
            if (Aliases.TryGetValue(value, out var alias))
            {
                return alias;
            }

            var upper = value.ToUpperInvariant();
            return Names.Contains(upper) ? upper : SqlExtensionTypes.Describe(value)?.Name ?? throw Invalid();
        }

        /// <summary>Quotes a field name.</summary>
        /// <param name="field">Input value.</param>
        /// <returns>Parsed result.</returns>
        private static string Quote(string field) => $"\"{field.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";

        /// <summary>Creates a declaration validation error.</summary>
        /// <returns>Parsed result.</returns>
        private static FormatException Invalid() => new("Invalid SQL logical type declaration.");

        /// <summary>Reads decimal precision and scale.</summary>
        /// <param name="root">Root name.</param>
        /// <returns>Parsed result.</returns>
        private SqlLogicalType ReadDecimal(string root)
        {
                const int defaultPrecision = 18;
                const int defaultScale = 3;
                var precision = defaultPrecision;
                var scale = defaultScale;
                if (Take('('))
                {
                    precision = ReadNumber();
                    scale = Take(',') ? ReadNumber() : 0;
                    Require(')');
                }

                if (precision is < 1 or > MaximumPrecision || scale > precision)
                {
                    throw Invalid();
                }

                return new($"DECIMAL({precision.ToString(CultureInfo.InvariantCulture)},{scale.ToString(CultureInfo.InvariantCulture)})", root, [], [], precision, scale);
        }

        /// <summary>Reads nested constructor children.</summary>
        /// <param name="root">Root name.</param>
        /// <param name="depth">Nesting depth.</param>
        /// <returns>Parsed result.</returns>
        private SqlLogicalType ReadNested(string root, int depth)
        {
                Require('(');
                var children = new List<SqlLogicalType>();
                var fields = new List<string>();
                var uniqueFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var parts = new List<string>();
                do
                {
                    var field = root is "STRUCT" or "UNION" ? ReadIdentifier() : null;
                    var child = ReadType(depth + 1);
                    children.Add(child);
                    if (field is not null)
                    {
                        if (!uniqueFields.Add(field))
                        {
                            throw Invalid();
                        }

                        fields.Add(field);
                        parts.Add($"{Quote(field)} {child.Name}");
                    }
                    else
                    {
                        parts.Add(child.Name);
                    }
                }
                while (Take(','));
                Require(')');
                if (!ValidArity(root, children.Count))
                {
                    throw Invalid();
                }

                return root == "LIST"
                    ? new($"{children[0].Name}[]", root, children.ToArray(), [])
                    : new($"{root}({string.Join(", ", parts)})", root, children.ToArray(), fields.ToArray());
        }

        /// <summary>Reads scalar and temporal declarations.</summary>
        /// <param name="root">Root name.</param>
        /// <returns>Parsed result.</returns>
        private SqlLogicalType ReadScalar(string root)
        {
                if (root is "TIME" or "TIMESTAMP")
                {
                    SkipSpace();
                    if (_position < text.Length && char.IsLetter(text[_position]))
                    {
                        var qualifier = ReadIdentifier().ToUpperInvariant();
                        if (qualifier is not ("WITH" or "WITHOUT")
                        || !ReadIdentifier().Equals("TIME", StringComparison.OrdinalIgnoreCase)
                        || !ReadIdentifier().Equals("ZONE", StringComparison.OrdinalIgnoreCase))
                        {
                            throw Invalid();
                        }

                        if (qualifier == "WITH")
                        {
                            root += " WITH TIME ZONE";
                        }
                    }
                }

                return new(root, root, [], []);
        }

        /// <summary>Reads a regular or quoted identifier.</summary>
        /// <returns>Parsed result.</returns>
        private string ReadIdentifier()
        {
            SkipSpace();
            if (_position == text.Length)
            {
                throw Invalid();
            }

            if (text[_position] == '"')
            {
                return ReadQuotedIdentifier();
            }

            var start = _position;
            while (_position < text.Length && (char.IsLetterOrDigit(text[_position]) || text[_position] == '_'))
            {
                _position++;
            }

            if (start == _position || char.IsDigit(text[start]))
            {
                throw Invalid();
            }

            return text[start.._position];
        }

        /// <summary>Reads quoted identifier content.</summary>
        /// <returns>Unescaped identifier.</returns>
        private string ReadQuotedIdentifier()
        {
                _position++;
                var builder = new StringBuilder();
                while (_position < text.Length)
                {
                    var character = text[_position];
                    _position++;
                    if (character != '"')
                    {
                        _ = builder.Append(character);
                    }
                    else if (_position < text.Length && text[_position] == '"')
                    {
                        _position++;
                        _ = builder.Append('"');
                    }
                    else
                    {
                        return builder.ToString();
                    }
                }

                throw Invalid();
        }

        /// <summary>Reads a nonnegative integer.</summary>
        /// <returns>Parsed result.</returns>
        private int ReadNumber()
        {
            SkipSpace();
            var start = _position;
            while (_position < text.Length && char.IsAsciiDigit(text[_position]))
            {
                _position++;
            }

            if (!int.TryParse(text.AsSpan(start, _position - start), NumberStyles.None, CultureInfo.InvariantCulture, out var value))
            {
                throw Invalid();
            }

            return value;
        }

        /// <summary>Requires punctuation.</summary>
        /// <param name="character">Input value.</param>
        private void Require(char character)
        {
            if (!Take(character))
            {
                throw Invalid();
            }
        }

        /// <summary>Consumes optional punctuation.</summary>
        /// <param name="character">Input value.</param>
        /// <returns>Parsed result.</returns>
        private bool Take(char character)
        {
            SkipSpace();
            if (_position == text.Length || text[_position] != character)
            {
                return false;
            }

            _position++;
            return true;
        }

        /// <summary>Skips declaration whitespace.</summary>
        private void SkipSpace()
        {
            while (_position < text.Length && char.IsWhiteSpace(text[_position]))
            {
                _position++;
            }
        }
    }
}
