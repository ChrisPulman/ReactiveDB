// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Resolves extension type names for one database handle.</summary>
internal sealed class SqlExtensionTypes
{
    /// <summary>Reserved start of every extension type name.</summary>
    private const string Prefix = "app_";

    /// <summary>Characters of an extension type name.</summary>
    private static readonly System.Buffers.SearchValues<char> NameCharacters =
        System.Buffers.SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_");

    /// <summary>Type position in a declaration, where an extension type ends the field or has list dimensions.</summary>
    private static readonly Regex Mention = new(
        @"\bapp_\w+\s*(?:[\[,)]|\z)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Codecs registered when the database was opened.</summary>
    private readonly ImmutableDictionary<string, ExtensionCodec> _codecs;

    /// <summary>Stored type names without a codec, shared with the recovery view.</summary>
    private readonly ConcurrentDictionary<string, SqlMissingType> _missing;

    /// <summary>Whether an unknown name comes from stored or unchecked text.</summary>
    private readonly bool _permissive;

    /// <summary>Initializes a new instance of the <see cref="SqlExtensionTypes"/> class.</summary>
    /// <param name="codecs">Registered codecs by name.</param>
    internal SqlExtensionTypes(ImmutableDictionary<string, ExtensionCodec> codecs)
        : this(codecs, new(StringComparer.OrdinalIgnoreCase), false)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="SqlExtensionTypes"/> class.</summary>
    /// <param name="codecs">Registered codecs by name.</param>
    /// <param name="missing">Known names without a codec.</param>
    /// <param name="permissive">Whether to accept unknown names.</param>
    private SqlExtensionTypes(ImmutableDictionary<string, ExtensionCodec> codecs, ConcurrentDictionary<string, SqlMissingType> missing, bool permissive)
    {
        _codecs = codecs;
        _missing = missing;
        _permissive = permissive;
    }

    /// <summary>Gets a registry without codecs.</summary>
    internal static ImmutableDictionary<string, ExtensionCodec> None { get; } =
        ImmutableDictionary.Create<string, ExtensionCodec>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets a value indicating whether stored text is being read or only checked for syntax.</summary>
    internal static bool Recovering => SqlStatementLimits.Active.Types is { _permissive: true };

    /// <summary>Checks the reserved namespace and identifier characters.</summary>
    /// <param name="name">Type name.</param>
    /// <returns>Whether the name can belong to an extension type.</returns>
    internal static bool IsName(string name) =>
        name.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)
        && name.Length > Prefix.Length
        && !name.AsSpan().ContainsAnyExcept(NameCharacters);

    /// <summary>Checks whether text may name an extension type.</summary>
    /// <param name="sql">SQL text.</param>
    /// <returns>Whether the reserved prefix occurs.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool Occurs(string sql) => sql.Contains(Prefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>Checks whether a declaration contains an extension type.</summary>
    /// <param name="declaration">Validated type declaration.</param>
    /// <returns>Whether values need an application codec.</returns>
    internal static bool Declares(string declaration) => Occurs(declaration) && Mention.IsMatch(declaration);

    /// <summary>Describes an extension type without requiring its codec.</summary>
    /// <param name="name">Type name.</param>
    /// <returns>Catalog description, or null for another type.</returns>
    internal static SqlTypeInfo? Describe(string name) => IsName(name) ? new(name.ToLowerInvariant()) : null;

    /// <summary>Resolves a type name in the current statement or recovery.</summary>
    /// <param name="name">Type name.</param>
    /// <returns>Conversion, or null for another type.</returns>
    /// <exception cref="FormatException">The type is not registered and does not occur in the stored catalog.</exception>
    internal static Func<object, object?>? Resolve(string name) => IsName(name)
        ? SqlStatementLimits.Active.Types?.Find(name) ?? throw new FormatException($"Unsupported type '{name}'. Register its codec with DatabaseSchema.RegisterCodec before opening the database.")
        : null;

    /// <summary>Restores a stored value, or keeps its bytes when the codec is missing or older.</summary>
    /// <param name="name">Stored codec name.</param>
    /// <param name="version">Stored payload version.</param>
    /// <param name="payload">Owned stored bytes.</param>
    /// <returns>Decoded or unavailable value.</returns>
    internal static object Restore(string name, int version, byte[] payload)
    {
        var codec = SqlStatementLimits.Active.Types?._codecs.GetValueOrDefault(name);
        return codec is null || codec.Version < version
            ? new SqlUnavailableValue(name, version, new(payload), codec?.Version)
            : codec.Restore(version, payload);
    }

    /// <summary>Enters a scope that accepts stored type names without a codec and remembers them.</summary>
    /// <returns>Scope for recovery or syntax checks.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal SqlStatementLimits.Scope Enter() =>
        new(SqlStatementLimits.Active with { Types = new(_codecs, _missing, true) });

    /// <summary>Publishes these names to a connection. A database without extension types keeps its default settings.</summary>
    /// <param name="owner">Connection state.</param>
    /// <returns>The same connection state.</returns>
    internal SqlConnectionRandom Attach(SqlConnectionRandom owner)
    {
        if ((!_codecs.IsEmpty || !_missing.IsEmpty) && !ReferenceEquals(owner.Types, this))
        {
            owner.Session.UseTypes(this);
        }

        return owner;
    }

    /// <summary>Finds the conversion for a name.</summary>
    /// <param name="name">Extension type name.</param>
    /// <returns>Conversion, or null when the name is unknown.</returns>
    private Func<object, object?>? Find(string name)
    {
        if (_codecs.TryGetValue(name, out var codec))
        {
            return codec.Converter;
        }

        var missing = _permissive
            ? _missing.GetOrAdd(name, static key => new(key.ToLowerInvariant()))
            : _missing.GetValueOrDefault(name);
        return missing is null ? null : missing.Convert;
    }
}
