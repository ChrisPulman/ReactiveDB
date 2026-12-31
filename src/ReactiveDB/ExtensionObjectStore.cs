// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Checks access to the objects of extensions and converts them to reserved catalog entries.</summary>
internal static class ExtensionObjectStore
{
    /// <summary>Catalog key prefix of a stored object entry.</summary>
    internal const string Entry = "\0extension";

    /// <summary>Largest payload in bytes.</summary>
    internal const int PayloadLimit = 16 * 1024 * 1024;

    /// <summary>Separates the extension from the object. Extension identifiers cannot contain it.</summary>
    private const char Separator = '/';

    /// <summary>Longest object name.</summary>
    private const int NameLimit = 128;

    /// <summary>Position of the version in a stored entry.</summary>
    private const int VersionIndex = 2;

    /// <summary>Position of the payload in a stored entry.</summary>
    private const int PayloadIndex = 3;

    /// <summary>Characters of an extension identifier.</summary>
    private static readonly SearchValues<char> ExtensionCharacters = SearchValues.Create("abcdefghijklmnopqrstuvwxyz0123456789_-.");

    /// <summary>Characters of an object name.</summary>
    private static readonly SearchValues<char> NameCharacters = SearchValues.Create("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789_-./");

    /// <summary>Gets the state of a database without extension objects.</summary>
    internal static ImmutableSortedDictionary<string, ExtensionObject> Empty { get; } = ImmutableSortedDictionary.Create<string, ExtensionObject>(StringComparer.Ordinal);

    /// <summary>Creates the catalog key of an object.</summary>
    /// <param name="extension">Owning extension.</param>
    /// <param name="name">Object name.</param>
    /// <returns>Case-sensitive key.</returns>
    /// <exception cref="ArgumentException">The object name is invalid.</exception>
    internal static string Key(string extension, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return IsName(name)
            ? extension + Separator + name
            : throw new ArgumentException("Object names require 1 to 128 ASCII letters, digits, dots, slashes, underscores or hyphens.", nameof(name));
    }

    /// <summary>Requires an active extension that stores objects.</summary>
    /// <param name="extensions">Extensions of the database.</param>
    /// <param name="name">Owning extension.</param>
    /// <returns>Newest object version that the extension reads, and the version that it writes.</returns>
    /// <exception cref="ExtensionException">The extension is missing, not active or stores no objects.</exception>
    internal static int Require(DatabaseExtensions? extensions, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (extensions?.Dispatcher.Find(name) is not { } descriptor)
        {
            throw Refuse(ExtensionErrorCode.NotBundled, name, "The application does not contain the extension that owns the object. Register it in the extension manifest of the database.");
        }

        if (!extensions.Dispatcher.Loaded.ContainsKey(name))
        {
            throw Refuse(ExtensionErrorCode.NotLoaded, name, "The extension that owns the object is not active. Run LOAD first.");
        }

        return descriptor.Application is { StorageVersion: > 0 } application ? application.StorageVersion : throw WithoutStorage(name);
    }

    /// <summary>Finds an object that a version of its extension can read.</summary>
    /// <param name="definitions">Catalog.</param>
    /// <param name="extension">Owning extension.</param>
    /// <param name="name">Object name.</param>
    /// <param name="version">Newest version that the extension reads.</param>
    /// <returns>Object, or null.</returns>
    /// <exception cref="ExtensionException">The extension stores no objects or is older than the object.</exception>
    internal static ExtensionObject? Find(SqlDefinitions definitions, string extension, string name, int version)
    {
        if (version == 0)
        {
            throw WithoutStorage(extension);
        }

        var stored = definitions.ExtensionObjects.GetValueOrDefault(Key(extension, name));
        return stored is null || stored.Version <= version
            ? stored
            : throw Refuse(
                ExtensionErrorCode.StorageVersionUnsupported,
                extension,
                string.Create(CultureInfo.InvariantCulture, $"Object '{name}' has storage version {stored.Version}, but the extension reads versions up to {version}."));
    }

    /// <summary>Writes the difference between two catalogs.</summary>
    /// <param name="writer">Checkpoint or journal writer.</param>
    /// <param name="before">Previous objects.</param>
    /// <param name="after">Committed objects.</param>
    internal static void Write(Utf8JsonWriter writer, ImmutableSortedDictionary<string, ExtensionObject> before, ImmutableSortedDictionary<string, ExtensionObject> after)
    {
        if (ReferenceEquals(before, after))
        {
            return;
        }

        foreach (var key in before.Keys)
        {
            if (after.ContainsKey(key))
            {
                continue;
            }

            writer.WriteStartArray();
            writer.WriteStringValue(Entry);
            writer.WriteStringValue(key);
            writer.WriteEndArray();
        }

        foreach (var (key, value) in after)
        {
            if (ReferenceEquals(before.GetValueOrDefault(key), value))
            {
                continue;
            }

            writer.WriteStartArray();
            writer.WriteStringValue(Entry);
            writer.WriteStringValue(key);
            writer.WriteNumberValue(value.Version);
            writer.WriteBase64StringValue(value.Payload.Span);
            writer.WriteEndArray();
        }
    }

    /// <summary>Checks the form of a stored entry.</summary>
    /// <param name="entry">Reserved entry.</param>
    /// <param name="journal">Whether the entry can remove an object.</param>
    /// <returns>Whether the entry is valid.</returns>
    internal static bool IsValid(JsonElement entry, bool journal)
    {
        var size = entry.GetArrayLength();
        return size > 1 && entry[1].ValueKind == JsonValueKind.String && IsKey(entry[1].GetString()!)
            && (size == VersionIndex ? journal : IsValue(entry, size));
    }

    /// <summary>Applies a validated entry.</summary>
    /// <param name="objects">Previous objects.</param>
    /// <param name="entry">Reserved entry.</param>
    /// <returns>Changed objects.</returns>
    internal static ImmutableSortedDictionary<string, ExtensionObject> Read(ImmutableSortedDictionary<string, ExtensionObject> objects, JsonElement entry)
    {
        var key = entry[1].GetString()!;
        if (entry.GetArrayLength() == VersionIndex)
        {
            return objects.Remove(key);
        }

        var separator = key.IndexOf(Separator);
        return objects.SetItem(key, new(key[..separator], key[(separator + 1)..], entry[VersionIndex].GetInt32(), entry[PayloadIndex].GetBytesFromBase64()));
    }

    /// <summary>Checks a stored version and payload.</summary>
    /// <param name="entry">Reserved entry.</param>
    /// <param name="size">Field count.</param>
    /// <returns>Whether both are valid.</returns>
    private static bool IsValue(JsonElement entry, int size) =>
        size == PayloadIndex + 1
        && entry[VersionIndex].ValueKind == JsonValueKind.Number && entry[VersionIndex].TryGetInt32(out var version) && version > 0
        && entry[PayloadIndex].ValueKind == JsonValueKind.String && entry[PayloadIndex].TryGetBytesFromBase64(out _);

    /// <summary>Checks a stored key.</summary>
    /// <param name="key">Catalog key.</param>
    /// <returns>Whether the key names an extension and an object.</returns>
    private static bool IsKey(string key)
    {
        var separator = key.IndexOf(Separator);
        return separator > 0 && char.IsAsciiLetterLower(key[0]) && !key.AsSpan(0, separator).ContainsAnyExcept(ExtensionCharacters) && IsName(key.AsSpan(separator + 1));
    }

    /// <summary>Checks an object name.</summary>
    /// <param name="name">Object name.</param>
    /// <returns>Whether the name is valid.</returns>
    private static bool IsName(ReadOnlySpan<char> name) => name.Length is > 0 and <= NameLimit && !name.ContainsAnyExcept(NameCharacters);

    /// <summary>Creates the failure for an extension without objects.</summary>
    /// <param name="extension">Extension identity.</param>
    /// <returns>Refusal.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ExtensionException WithoutStorage(string extension) =>
        Refuse(ExtensionErrorCode.StorageVersionUnsupported, extension, "The extension does not declare a storage version.");

    /// <summary>Creates a refusal.</summary>
    /// <param name="code">Stable reason.</param>
    /// <param name="extension">Extension identity.</param>
    /// <param name="detail">Description.</param>
    /// <returns>Refusal.</returns>
    private static ExtensionException Refuse(ExtensionErrorCode code, string extension, string detail) => new(code, extension, ExtensionPhase.Storage, detail);
}
