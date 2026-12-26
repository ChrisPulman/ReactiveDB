// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Identifies a versioned storage codec for one application-defined SQL type.</summary>
/// <remarks>Derive from <see cref="ExtensionCodec{T}"/> and register the codec with <see cref="DatabaseSchema.RegisterCodec"/>.</remarks>
[System.Diagnostics.DebuggerDisplay("{Name} version {Version}")]
public abstract class ExtensionCodec
{
    /// <summary>Initializes a new instance of the <see cref="ExtensionCodec"/> class.</summary>
    /// <param name="name">SQL type name.</param>
    /// <param name="version">Payload version written by this codec.</param>
    /// <exception cref="ArgumentException">The name is not app_ followed by ASCII letters, digits or underscores.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The version is not positive.</exception>
    private protected ExtensionCodec(string name, int version)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfLessThan(version, 1);
        if (!SqlExtensionTypes.IsName(name))
        {
            throw new ArgumentException("Extension type names require app_ followed by ASCII letters, digits or underscores.", nameof(name));
        }

        Name = name.ToLowerInvariant();
        Version = version;
        Converter = Convert;
    }

    /// <summary>Gets the lowercase SQL type name, which also identifies the codec beside each stored value.</summary>
    public string Name { get; }

    /// <summary>Gets the payload version that this codec writes. It reads this version and every earlier version.</summary>
    public int Version { get; }

    /// <summary>Gets the shared column and cast conversion.</summary>
    internal Func<object, object?> Converter { get; }

    /// <summary>Restores a stored payload.</summary>
    /// <param name="version">Payload version, at most the version of this codec.</param>
    /// <param name="payload">Owned stored bytes.</param>
    /// <returns>The decoded value, which keeps the stored bytes.</returns>
    internal abstract ExtensionValue Restore(int version, byte[] payload);

    /// <summary>Orders two decoded values that belong to codecs with the same name.</summary>
    /// <param name="left">First decoded value.</param>
    /// <param name="right">Second decoded value.</param>
    /// <returns>Relative order, or zero without an order defined by the codec.</returns>
    internal abstract int Order(object left, object right);

    /// <summary>Formats a decoded value.</summary>
    /// <param name="value">Decoded value.</param>
    /// <returns>SQL text.</returns>
    internal abstract string Render(object value);

    /// <summary>Converts text or a value of the same type.</summary>
    /// <param name="value">SQL operand.</param>
    /// <returns>The converted value, or null when the operand has an unrelated type.</returns>
    private protected abstract object? Convert(object value);
}
