// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB;

/// <summary>Immutable native text collation and matching equality/hash policy.</summary>
internal sealed class SqlCollation : IComparer<string>, IEqualityComparer<string>
{
    /// <summary>Whether case folding is requested.</summary>
    private readonly bool _case;

    /// <summary>The optional normalization transform.</summary>
    private readonly string _transform;

    /// <summary>Initializes a new instance of the <see cref="SqlCollation"/> class.</summary>
    /// <param name="foldCase">Whether case is folded.</param>
    /// <param name="transform">Normalization transform.</param>
    private SqlCollation(bool foldCase, string transform)
    {
        _case = foldCase;
        _transform = transform;
        var simple = foldCase ? "nocase" : "binary";
        var combined = foldCase ? $"nocase.{transform}" : transform;
        Name = transform.Length == 0 ? simple : combined;
    }

    /// <summary>Gets the binary UTF8 collation.</summary>
    internal static SqlCollation Binary { get; } = new(false, string.Empty);

    /// <summary>Gets the canonical case insensitive descriptor identity.</summary>
    internal string Name { get; }

    /// <inheritdoc/>
    public int Compare(string? x, string? y)
    {
        if (x is null)
        {
            return y is null ? 0 : -1;
        }

        return y is null ? 1 : Encoding.UTF8.GetBytes(Key(x)).AsSpan().SequenceCompareTo(Encoding.UTF8.GetBytes(Key(y)));
    }

    /// <inheritdoc/>
    public bool Equals(string? x, string? y) => Compare(x, y) == 0;

    /// <inheritdoc/>
    public int GetHashCode(string obj)
    {
        ArgumentNullException.ThrowIfNull(obj);
        HashCode hash = default;
        hash.AddBytes(Encoding.UTF8.GetBytes(Key(obj)));
        return hash.ToHashCode();
    }

    /// <summary>Binds a supported collation name or chain.</summary>
    /// <param name="name">Requested name.</param>
    /// <returns>The immutable comparison policy.</returns>
    /// <exception cref="FormatException">The name or chain is unsupported.</exception>
    internal static SqlCollation Parse(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var parts = name.ToLowerInvariant().Split('.');
        var foldCase = false;
        var transform = string.Empty;
        foreach (var part in parts)
        {
            switch (part)
            {
                case "binary" or "c" or "posix" when parts.Length == 1:
                    return Binary;
                case "nocase" when !foldCase:
                {
                    foldCase = true;
                    break;
                }

                case "noaccent" or "nfc" when transform.Length == 0:
                {
                    transform = part;
                    break;
                }

                default:
                    throw new FormatException($"Unsupported collation: {name}");
            }
        }

        return new(foldCase, transform);
    }

    /// <summary>Resolves operand descriptors, rejecting conflicting explicit policies.</summary>
    /// <param name="left">Left explicit policy or null.</param>
    /// <param name="right">Right explicit policy or null.</param>
    /// <returns>The bound policy.</returns>
    /// <exception cref="FormatException">Explicit policies conflict.</exception>
    internal static SqlCollation Resolve(SqlCollation? left, SqlCollation? right)
    {
        if (left is not null && right is not null && left.Name != right.Name)
        {
            throw new FormatException("Conflicting collations.");
        }

        return left ?? right ?? Binary;
    }

    /// <summary>Produces the shared comparison and hashing key.</summary>
    /// <param name="value">Input text.</param>
    /// <returns>Transformed text.</returns>
    private string Key(string value)
    {
        if (_transform == "noaccent")
        {
            var builder = new StringBuilder();
            foreach (var rune in value.Normalize(NormalizationForm.FormD).EnumerateRunes())
            {
                if (Rune.GetUnicodeCategory(rune) != UnicodeCategory.NonSpacingMark)
                {
                    _ = builder.Append(rune);
                }
            }

            value = builder.ToString();
        }
        else if (_transform == "nfc")
        {
            value = value.Normalize(NormalizationForm.FormC);
        }

        return _case ? value.ToLowerInvariant() : value;
    }
}
