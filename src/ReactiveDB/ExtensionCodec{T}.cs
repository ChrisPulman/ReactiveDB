// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Defines the text form, storage format and optional order of one application-defined SQL type.</summary>
/// <typeparam name="T">Immutable CLR type of a decoded value.</typeparam>
/// <remarks>
/// The database calls a codec from concurrent queries, commits and recovery, so implementations must be thread-safe.
/// Equal values must encode to equal bytes, and different values to different bytes, because SQL equality, grouping and
/// joins compare the encoded form.
/// </remarks>
[System.Diagnostics.DebuggerDisplay("{Name} version {Version}")]
public abstract class ExtensionCodec<T> : ExtensionCodec
    where T : notnull
{
    /// <summary>Initializes a new instance of the <see cref="ExtensionCodec{T}"/> class.</summary>
    /// <param name="name">SQL type name: app_ followed by ASCII letters, digits or underscores. Case is ignored.</param>
    /// <param name="version">Positive payload version. Increase it whenever <see cref="Encode"/> changes its format.</param>
    /// <exception cref="ArgumentException">The name is invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The version is not positive.</exception>
    protected ExtensionCodec(string name, int version)
        : base(name, version)
    {
    }

    /// <summary>Gets the order used by SQL comparisons and sorting, or null to order by the encoded bytes.</summary>
    /// <remarks>Values that compare as equal but have different encodings are ordered by their encoded bytes.</remarks>
    protected virtual Comparison<T>? Ordering => null;

    /// <summary>Encodes a CLR value for use as a SQL parameter.</summary>
    /// <param name="value">Value to encode.</param>
    /// <returns>An immutable SQL value of this type.</returns>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="InvalidOperationException"><see cref="Encode"/> returned null.</exception>
    public ExtensionValue CreateValue(T value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var payload = Pack(value);
        return new(this, value, Version, payload, payload);
    }

    /// <inheritdoc/>
    internal sealed override ExtensionValue Restore(int version, byte[] payload)
    {
        try
        {
            var value = Decode(payload, version);
            return value is null
                ? throw new FormatException("The codec returned null.")
                : new(this, value, version, payload, version == Version ? payload : Pack(value));
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            throw new InvalidDataException($"The codec '{Name}' cannot decode a stored version {version} payload.", error);
        }
    }

    /// <inheritdoc/>
    internal sealed override int Order(object left, object right) =>
        Ordering is { } compare && left is T first && right is T second ? compare(first, second) : 0;

    /// <inheritdoc/>
    internal sealed override string Render(object value) => Format((T)value);

    /// <summary>Reads the SQL text form of a value.</summary>
    /// <param name="text">Text from a literal, cast or import.</param>
    /// <returns>The parsed value.</returns>
    /// <exception cref="FormatException">Throw this when the text is invalid. TRY_CAST then returns NULL.</exception>
    protected abstract T Parse(string text);

    /// <summary>Writes the culture-independent SQL text form that <see cref="Parse"/> accepts.</summary>
    /// <param name="value">Value to format.</param>
    /// <returns>The text form.</returns>
    protected abstract string Format(T value);

    /// <summary>Writes the canonical payload for the current version.</summary>
    /// <param name="value">Value to encode.</param>
    /// <returns>The payload, which can be empty. The database copies it.</returns>
    protected abstract byte[] Encode(T value);

    /// <summary>Reads and validates a payload written by this version or an earlier one.</summary>
    /// <param name="payload">Stored bytes, valid only during the call.</param>
    /// <param name="version">Payload version, from 1 to <see cref="ExtensionCodec.Version"/>.</param>
    /// <returns>The decoded value.</returns>
    /// <exception cref="FormatException">Throw this when the payload is corrupt. Opening the database then fails.</exception>
    protected abstract T Decode(ReadOnlySpan<byte> payload, int version);

    /// <inheritdoc/>
    private protected sealed override object? Convert(object value) => value switch
    {
        string text => CreateValue(Parse(text)),
        ExtensionValue extension when ReferenceEquals(extension.Codec, this) => extension,
        ExtensionValue { Value: T decoded } extension when extension.CodecName == Name => CreateValue(decoded),
        SqlUnavailableValue unavailable when unavailable.CodecName == Name => unavailable,
        _ => null,
    };

    /// <summary>Detaches an encoded payload from the codec.</summary>
    /// <param name="value">Value to encode.</param>
    /// <returns>Owned bytes.</returns>
    /// <exception cref="InvalidOperationException">The codec returned null.</exception>
    private byte[] Pack(T value) =>
        Encode(value) is { } payload ? (byte[])payload.Clone() : throw new InvalidOperationException($"The codec '{Name}' returned no payload.");
}
