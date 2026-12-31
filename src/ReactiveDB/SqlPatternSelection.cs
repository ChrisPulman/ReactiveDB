// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Filters typed string lanes using a bound SQL pattern.</summary>
internal sealed class SqlPatternSelection
{
    /// <summary>Rows between cancellation checks.</summary>
    private const int CancellationChunk = 256;

    /// <summary>Bound pattern.</summary>
    private readonly string _pattern;

    /// <summary>Bound escape.</summary>
    private readonly string _escape;

    /// <summary>Whether invariant case folding is required.</summary>
    private readonly bool _insensitive;

    /// <summary>Whether shell wildcards are required.</summary>
    private readonly bool _glob;

    /// <summary>Optional compiled similar expression.</summary>
    private readonly SqlNamePattern? _similar;

    /// <summary>Whether to invert non-null matches.</summary>
    private readonly bool _negated;

    /// <summary>Simple literal, when safe for ordinal matching.</summary>
    private readonly string? _literal;

    /// <summary>Invariant folded prefix for case-insensitive BMP matching.</summary>
    private readonly string? _prefix;

    /// <summary>Whether the simple pattern permits leading characters.</summary>
    private readonly bool _leading;

    /// <summary>Whether the simple pattern permits trailing characters.</summary>
    private readonly bool _trailing;

    /// <summary>Initializes a new instance of the <see cref="SqlPatternSelection"/> class.</summary>
    /// <param name="pattern">Bound pattern.</param>
    /// <param name="escape">Bound escape.</param>
    /// <param name="insensitive">Use invariant case folding.</param>
    /// <param name="glob">Use shell wildcards.</param>
    /// <param name="similar">Compiled similar expression.</param>
    /// <param name="negated">Invert non-null matches.</param>
    internal SqlPatternSelection(string pattern, string escape, bool insensitive, bool glob, SqlNamePattern? similar, bool negated)
    {
        _pattern = pattern;
        _escape = escape;
        _insensitive = insensitive;
        _glob = glob;
        _similar = similar;
        _negated = negated;
        if (glob || similar is not null || escape.Length != 0)
        {
            return;
        }

        _leading = pattern.StartsWith('%');
        _trailing = pattern.EndsWith('%');
        var start = _leading ? 1 : 0;
        var length = Math.Max(0, pattern.Length - start - (_trailing ? 1 : 0));
        var literal = pattern.AsSpan(start, length);
        if (literal.ContainsAny('%', '_'))
        {
            return;
        }

        if (CanFoldPrefix(literal))
        {
            _prefix = literal.ToString().ToUpperInvariant();
            return;
        }

        if (System.Text.Ascii.IsValid(literal))
        {
            _literal = literal.ToString();
        }
    }

    /// <summary>Writes matching lane indexes in their original input order.</summary>
    /// <param name="values">Typed source values.</param>
    /// <param name="input">Optional source lane indexes.</param>
    /// <param name="destination">Storage for selected lane indexes.</param>
    /// <param name="token">Cancellation token checked between chunks.</param>
    /// <returns>The number of selected lanes.</returns>
    internal int Filter(ReadOnlySpan<string?> values, ReadOnlyMemory<int>? input, Span<int> destination, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var count = input?.Length ?? values.Length;
        var lanes = input.GetValueOrDefault().Span;
        var written = 0;
        for (var offset = 0; offset < count; offset++)
        {
            if (offset % CancellationChunk == 0)
            {
                token.ThrowIfCancellationRequested();
            }

            var lane = input.HasValue ? lanes[offset] : offset;
            if (values[lane] is not { } value || Matches(value, token) == _negated)
            {
                continue;
            }

            destination[written] = lane;
            written++;
        }

        return written;
    }

    /// <summary>Detects inputs requiring scalar decoding.</summary>
    /// <param name="value">Input text.</param>
    /// <returns>Whether a surrogate code unit was found.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool HasSurrogate(ReadOnlySpan<char> value) => value.ContainsAnyInRange('\uD800', '\uDFFF');

    /// <summary>Compares a pre-folded prefix with non-surrogate input.</summary>
    /// <param name="value">Input text.</param>
    /// <param name="prefix">Folded prefix.</param>
    /// <returns>Whether the input starts with the prefix.</returns>
    private static bool FoldedPrefix(string value, string prefix)
    {
        if (value.Length < prefix.Length)
        {
            return false;
        }

        for (var index = 0; index < prefix.Length; index++)
        {
            if (char.ToUpperInvariant(value[index]) != prefix[index])
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Checks whether a prefix can be folded without splitting a scalar.</summary>
    /// <param name="literal">Literal component of the pattern.</param>
    /// <returns>Whether a folded prefix is safe.</returns>
    private bool CanFoldPrefix(ReadOnlySpan<char> literal) => _insensitive && !_leading && _trailing && !HasSurrogate(literal);

    /// <summary>Matches one non-null value without allocating substrings.</summary>
    /// <param name="value">Source string.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>Whether the value matches.</returns>
    private bool Matches(string value, CancellationToken token)
    {
        if (_prefix is { } prefix && !HasSurrogate(value))
        {
            return FoldedPrefix(value, prefix);
        }

        if (_literal is { } literal && System.Text.Ascii.IsValid(value))
        {
            var comparison = _insensitive ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            return (_leading, _trailing) switch
            {
                (true, true) => value.Contains(literal, comparison),
                (true, false) => value.EndsWith(literal, comparison),
                (false, true) => value.StartsWith(literal, comparison),
                _ => value.Equals(literal, comparison),
            };
        }

        if (_glob)
        {
            return SqlGlob.Match(value, _pattern, token);
        }

        return _similar is { } similar
            ? similar.MatchesWhole(value)
            : SqlLike.Match(value, _pattern, _escape, _insensitive, token: token) == true;
    }
}
