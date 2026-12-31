// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Host settings for opening a file-backed database.</summary>
[System.Diagnostics.DebuggerDisplay("Encrypted = {KeyProvider is not null}")]
public sealed class DatabaseFileOptions
{
    /// <summary>Gets the source of wrapping keys, or null for an unencrypted database.</summary>
    /// <remarks>
    /// With a provider, a new database is created encrypted and an existing one must be encrypted. Without a provider, an encrypted
    /// database is rejected. An existing file never changes between the two forms on open.
    /// </remarks>
    public IDatabaseKeyProvider? KeyProvider { get; init; }

    /// <summary>Gets the extensions and the host policy, or null for the built-in extensions only.</summary>
    /// <remarks>A file opens without the extensions that own its objects. Only access to those objects fails. SQL LOAD activates an extension.</remarks>
    public ApplicationExtensionManifest? Extensions { get; init; }
}
