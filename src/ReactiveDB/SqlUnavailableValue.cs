// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Keeps the stored bytes of a value whose codec is missing or older than the value.</summary>
/// <param name="CodecName">Stored codec name.</param>
/// <param name="Version">Stored payload version.</param>
/// <param name="Payload">Stored bytes.</param>
/// <param name="RegisteredVersion">Version of the registered codec, if any.</param>
internal sealed record SqlUnavailableValue(string CodecName, int? Version, Blob Payload, int? RegisteredVersion)
{
    /// <summary>Creates a marker for a computed value whose inputs cannot be read. Each marker is distinct, so it cannot cause a duplicate key.</summary>
    /// <param name="error">Failure raised by the expression.</param>
    /// <returns>A marker that is never stored.</returns>
    internal static SqlUnavailableValue From(ExtensionCodecUnavailableException error) =>
        new(error.CodecName!, error.StoredVersion, new(Guid.NewGuid().ToByteArray()), error.RegisteredVersion);

    /// <summary>Returns a value only when all of its parts can be read.</summary>
    /// <param name="value">Stored cell.</param>
    /// <returns>The same value.</returns>
    /// <exception cref="ExtensionCodecUnavailableException">A part needs an unavailable codec.</exception>
    internal static object? Require(object? value) => Find(value) is { } missing ? throw missing.Error() : value;

    /// <summary>Returns a projected cell unless it only marks a failed read.</summary>
    /// <param name="value">Projected cell.</param>
    /// <returns>The same value.</returns>
    /// <exception cref="ExtensionCodecUnavailableException">The cell needs an unavailable codec.</exception>
    internal static object? Reveal(object? value) => value is SqlUnavailableValue missing ? throw missing.Error() : value;

    /// <summary>Returns a projected row unless one of its cells only marks a failed read.</summary>
    /// <param name="values">Projected cells.</param>
    /// <returns>The same cells.</returns>
    /// <exception cref="ExtensionCodecUnavailableException">A cell needs an unavailable codec.</exception>
    internal static object?[] RevealAll(object?[] values)
    {
        foreach (var value in values)
        {
            _ = Reveal(value);
        }

        return values;
    }

    /// <summary>Creates the error for reading this value.</summary>
    /// <returns>Error that names the codec.</returns>
    internal ExtensionCodecUnavailableException Error() => new(CodecName, Version, RegisteredVersion);

    /// <summary>Finds the first unavailable part of a cell.</summary>
    /// <param name="value">Scalar or composite value.</param>
    /// <returns>The unavailable part, or null.</returns>
    private static SqlUnavailableValue? Find(object? value) => value switch
    {
        null or ManagedGeometry or ExtensionValue => null,
        SqlUnavailableValue missing => missing,
        Variant variant => variant.Unavailable,
        SqlUnion.Value union => Find(union.Member),
        SqlMap map => FindEntry(map),
        SqlStructValue fields => FindItem(fields.Values),
        IReadOnlyList<object?> items => FindItem(items),
        _ => null,
    };

    /// <summary>Finds the first unavailable key or value of a map.</summary>
    /// <param name="map">Stored map.</param>
    /// <returns>The unavailable part, or null.</returns>
    private static SqlUnavailableValue? FindEntry(SqlMap map)
    {
        foreach (var entry in map)
        {
            if ((Find(entry.Key) ?? Find(entry.Value)) is { } missing)
            {
                return missing;
            }
        }

        return null;
    }

    /// <summary>Finds the first unavailable element.</summary>
    /// <param name="items">List elements, tuple positions or struct fields.</param>
    /// <returns>The unavailable part, or null.</returns>
    private static SqlUnavailableValue? FindItem(IEnumerable<object?> items)
    {
        foreach (var item in items)
        {
            if (Find(item) is { } missing)
            {
                return missing;
            }
        }

        return null;
    }
}
