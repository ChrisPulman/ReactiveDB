// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>An immutable SQL value of an application-defined type. Equality uses the codec name and the encoded value.</summary>
[System.Diagnostics.DebuggerDisplay("{CodecName}: {Value}")]
public sealed class ExtensionValue : IEquatable<ExtensionValue>
{
    /// <summary>Payload in the format of the current codec version.</summary>
    private readonly byte[] _key;

    /// <summary>Payload as stored.</summary>
    private readonly byte[] _payload;

    /// <summary>Initializes a new instance of the <see cref="ExtensionValue"/> class.</summary>
    /// <param name="codec">Codec that decoded or created the value.</param>
    /// <param name="value">Decoded value.</param>
    /// <param name="version">Version of the stored payload.</param>
    /// <param name="payload">Owned stored bytes.</param>
    /// <param name="key">Owned bytes in the current codec version.</param>
    internal ExtensionValue(ExtensionCodec codec, object value, int version, byte[] payload, byte[] key)
    {
        Codec = codec;
        Value = value;
        Version = version;
        _payload = payload;
        _key = key;
    }

    /// <summary>Gets the SQL type name, which is also the codec name.</summary>
    public string CodecName => Codec.Name;

    /// <summary>Gets the version of the stored payload. An older value keeps its version until it is written again.</summary>
    public int Version { get; }

    /// <summary>Gets the decoded CLR value.</summary>
    public object Value { get; }

    /// <summary>Gets the codec that decoded or created the value.</summary>
    internal ExtensionCodec Codec { get; }

    /// <summary>Gets the stored bytes.</summary>
    internal ReadOnlySpan<byte> Payload => _payload;

    /// <inheritdoc/>
    public bool Equals(ExtensionValue? other) => other is not null && CodecName == other.CodecName && _key.AsSpan().SequenceEqual(other._key);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as ExtensionValue);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        HashCode hash = default;
        hash.AddBytes(_key);
        return hash.ToHashCode();
    }

    /// <summary>Returns the SQL text form produced by the codec.</summary>
    /// <returns>Text that the codec can parse.</returns>
    public override string ToString() => Codec.Render(Value);

    /// <summary>Orders values of one type by the codec order and then by their encoded bytes.</summary>
    /// <param name="other">Other value.</param>
    /// <returns>Relative order.</returns>
    /// <exception cref="InvalidOperationException">The values have different types.</exception>
    internal int CompareTo(ExtensionValue other)
    {
        if (CodecName != other.CodecName)
        {
            throw new InvalidOperationException($"Cannot compare values of types '{CodecName}' and '{other.CodecName}'.");
        }

        var bytes = _key.AsSpan().SequenceCompareTo(other._key);
        var order = bytes == 0 ? 0 : Codec.Order(Value, other.Value);
        return order == 0 ? bytes : order;
    }
}
