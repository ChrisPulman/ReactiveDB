// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB;

/// <summary>Immutable native text collation and matching equality/hash policy.</summary>
internal sealed class SqlCollation : IComparer<string>, IEqualityComparer<string>, IEqualityComparer<object?>
{
    /// <summary>Pinned data and algorithm version of locale collations. Changing it invalidates persisted orderings.</summary>
    internal const string LocaleDataVersion = "cldr-46";

    /// <summary>Version of the collations that do not use locale data.</summary>
    internal const string BuiltInVersion = "1";

    /// <summary>Maximum UTF16 code units encoded in one hash block.</summary>
    private const int HashBlockLength = 64;

    /// <summary>Maximum UTF8 bytes needed per UTF16 code unit, including replacement fallback.</summary>
    private const int MaximumBytesPerCharacter = 3;

    /// <summary>Number of bytes packed into one hash input word.</summary>
    private const int HashWordLength = sizeof(int);

    /// <summary>Version of the managed sort-key contract.</summary>
    private const byte SortKeyVersion = 1;

    /// <summary>Whether case folding is requested.</summary>
    private readonly bool _case;

    /// <summary>The optional normalization transform.</summary>
    private readonly string _transform;

    /// <summary>Locale rules, or null for the built-in policies.</summary>
    private readonly SqlLocaleCollation? _locale;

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

    /// <summary>Initializes a new instance of the <see cref="SqlCollation"/> class.</summary>
    /// <param name="locale">Locale rules.</param>
    private SqlCollation(SqlLocaleCollation locale)
    {
        _transform = string.Empty;
        _locale = locale;
        Name = locale.Name;
    }

    /// <summary>Initializes a new instance of the <see cref="SqlCollation"/> class.</summary>
    /// <param name="element">Collation of the elements, or null for a struct whose fields have their own collations.</param>
    /// <param name="name">Name used to compare policies.</param>
    private SqlCollation(SqlCollation? element, string name)
    {
        _transform = string.Empty;
        Element = element;
        IsNested = true;
        Name = name;
    }

    /// <summary>Gets the binary UTF8 collation.</summary>
    internal static SqlCollation Binary { get; } = new(false, string.Empty);

    /// <summary>Gets the marker of a struct with a collated field.</summary>
    internal static SqlCollation Record { get; } = new(null, "struct field");

    /// <summary>Gets a value indicating whether the collation belongs to the text inside a list or struct.</summary>
    internal bool IsNested { get; }

    /// <summary>Gets the collation of list elements, or null for a scalar or a struct.</summary>
    internal SqlCollation? Element { get; }

    /// <summary>Gets a value indicating whether locale rules define this collation.</summary>
    internal bool IsLocale => _locale is not null;

    /// <summary>Gets the canonical case insensitive descriptor identity.</summary>
    internal string Name { get; }

    /// <summary>Gets the pinned data version that defines the order.</summary>
    internal string DataVersion => IsLocale ? LocaleDataVersion : BuiltInVersion;

    /// <summary>Gets the persistent identity: locale, strength, normalization, case behavior and data version.</summary>
    internal string Identity
    {
        get
        {
            if (_locale is not null)
            {
                return $"{_locale.Description};data={LocaleDataVersion}";
            }

            var normalization = _transform.Length == 0 ? "none" : _transform;
            return $"locale=none;strength=binary;normalization={normalization};case={(_case ? "ignored" : "binary")};data={BuiltInVersion}";
        }
    }

    /// <inheritdoc/>
    public int Compare(string? x, string? y)
    {
        if (x is null)
        {
            return y is null ? 0 : -1;
        }

        if (y is null)
        {
            return 1;
        }

        if (_locale is not null)
        {
            return _locale.Compare(x, y);
        }

        var left = Key(x).AsSpan();
        var right = Key(y).AsSpan();
        var prefixLength = left.CommonPrefixLength(right);
        if (prefixLength > 0 && char.IsHighSurrogate(left[prefixLength - 1]))
        {
            // A shared high surrogate can pair with different following code units.
            prefixLength--;
        }

        var leftIndex = prefixLength;
        var rightIndex = prefixLength;
        while (leftIndex < left.Length && rightIndex < right.Length)
        {
            // UTF8 byte order is scalar order, including the supplementary planes.
            var difference = ReadScalar(left, ref leftIndex) - ReadScalar(right, ref rightIndex);
            if (difference != 0)
            {
                return difference;
            }
        }

        return (left.Length - leftIndex).CompareTo(right.Length - rightIndex);
    }

    /// <inheritdoc/>
    public bool Equals(string? x, string? y) => Compare(x, y) == 0;

    /// <inheritdoc/>
    public int GetHashCode(string obj)
    {
        ArgumentNullException.ThrowIfNull(obj);
        if (_locale is not null)
        {
            return _locale.GetHashCode(obj);
        }

        HashCode hash = default;
        var key = Key(obj).AsSpan();
        Span<byte> buffer = stackalloc byte[(HashBlockLength * MaximumBytesPerCharacter) + HashWordLength - 1];
        var pending = 0;
        while (key.Length > HashBlockLength)
        {
            var length = HashBlockLength;
            if (char.IsHighSurrogate(key[length - 1]))
            {
                // Keep surrogate pairs together across encoding blocks.
                length--;
            }

            var written = pending + Encoding.UTF8.GetBytes(key[..length], buffer[pending..]);

            // Carry partial words so equivalent text hashes identically across block boundaries.
            var alignedLength = written - (written % HashWordLength);
            hash.AddBytes(buffer[..alignedLength]);
            pending = written - alignedLength;
            buffer[alignedLength..written].CopyTo(buffer);
            key = key[length..];
        }

        var finalLength = pending + Encoding.UTF8.GetBytes(key, buffer[pending..]);
        hash.AddBytes(buffer[..finalLength]);
        return hash.ToHashCode();
    }

    /// <inheritdoc/>
    bool IEqualityComparer<object?>.Equals(object? x, object? y) => Compare((string?)x, (string?)y) == 0;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    int IEqualityComparer<object?>.GetHashCode(object obj) => GetHashCode(Text(obj)!);

    /// <summary>Describes a list whose elements have a collation.</summary>
    /// <param name="element">Element collation.</param>
    /// <returns>List policy, or null when the elements compare by their original text.</returns>
    internal static SqlCollation? Nested(SqlCollation element) => ReferenceEquals(element, Binary) ? null : new(element, $"{element.Name}[]");

    /// <summary>Binds a supported collation name or chain.</summary>
    /// <param name="name">Requested name.</param>
    /// <returns>The immutable comparison policy.</returns>
    /// <exception cref="FormatException">The name or chain is unsupported.</exception>
    internal static SqlCollation Parse(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var parts = name.ToLowerInvariant().Split('.');
        if (SqlLocaleCollation.Find(parts) is { } locale)
        {
            return new(locale);
        }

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

    /// <summary>Checks a key that has a collation.</summary>
    /// <param name="value">Grouping or set key.</param>
    /// <returns>Text, or null for an SQL null.</returns>
    /// <exception cref="FormatException">The key is not text.</exception>
    internal static string? Text(object? value) => value is null ? null : value as string ?? throw SqlTextPolicy.NotText(value);

    /// <summary>Gives the text whose characters decide equality.</summary>
    /// <param name="value">Input text.</param>
    /// <returns>Transformed text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string Transform(string value) => Key(value);

    /// <summary>Encodes a binary-comparable key whose byte order matches <see cref="Compare(string?, string?)"/>.</summary>
    /// <param name="value">Input text.</param>
    /// <returns>Contract version byte followed by the UTF-8 comparison key or the locale weights.</returns>
    internal byte[] SortKey(string value)
    {
        if (_locale is not null)
        {
            return _locale.SortKey(value);
        }

        var key = Key(value);
        var bytes = new byte[Encoding.UTF8.GetByteCount(key) + 1];
        bytes[0] = SortKeyVersion;
        _ = Encoding.UTF8.GetBytes(key, bytes.AsSpan(1));
        return bytes;
    }

    /// <summary>Reads a scalar with the same replacement fallback as UTF8 encoding.</summary>
    /// <param name="text">Nonempty remaining input.</param>
    /// <param name="index">Current position, advanced past the scalar.</param>
    /// <returns>The scalar value or the replacement character for an unpaired surrogate.</returns>
    private static int ReadScalar(ReadOnlySpan<char> text, ref int index)
    {
        var character = text[index];
        if (!char.IsSurrogate(character))
        {
            index++;
            return character;
        }

        _ = Rune.DecodeFromUtf16(text[index..], out var rune, out var consumed);
        index += consumed;
        return rune.Value;
    }

    /// <summary>Produces the shared comparison and hashing key.</summary>
    /// <param name="value">Input text.</param>
    /// <returns>Transformed text.</returns>
    private string Key(string value)
    {
        if (_transform == "noaccent")
        {
            var builder = new StringBuilder();
            foreach (var rune in UnicodeCanonical.Decompose(value).EnumerateRunes())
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
            value = UnicodeCanonical.Compose(value);
        }

        return _case ? value.ToLowerInvariant() : value;
    }
}
