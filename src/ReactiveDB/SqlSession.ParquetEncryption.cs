// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;

namespace ReactiveDB;

/// <summary>Host-owned Parquet encryption registrations, never persisted in SQL catalogs.</summary>
internal sealed partial class SqlSession
{
    /// <summary>Read and write capabilities indexed by an opaque host name.</summary>
    private readonly ConcurrentDictionary<string, (ParquetEncryptionReadOptions? Read, ParquetEncryptionWriteOptions? Write)> _parquetEncryption = new(StringComparer.Ordinal);

    /// <summary>Registers a host capability without exposing its keys to SQL.</summary>
    /// <param name="name">Opaque profile name.</param>
    /// <param name="read">Optional read capability.</param>
    /// <param name="write">Optional write capability.</param>
    /// <exception cref="ArgumentException">The name is empty or no capability is supplied.</exception>
    internal void RegisterParquetEncryption(string name, ParquetEncryptionReadOptions? read, ParquetEncryptionWriteOptions? write)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (read is null && write is null)
        {
            throw new ArgumentException("A Parquet encryption profile requires a read or write capability.");
        }

        _parquetEncryption[name] = (read, write);
    }

    /// <summary>Resolves an explicitly granted read capability.</summary>
    /// <param name="name">Opaque SQL profile name, or null.</param>
    /// <returns>The registered capability, or null for unconfigured input.</returns>
    /// <exception cref="UnauthorizedAccessException">No matching read capability exists.</exception>
    internal ParquetEncryptionReadOptions? ParquetReadEncryption(string? name)
    {
        if (name is null)
        {
            return null;
        }

        return _parquetEncryption.TryGetValue(name, out var profile) && profile.Read is { } read
            ? read
            : throw new UnauthorizedAccessException("The host has not granted the requested Parquet read encryption profile.");
    }

    /// <summary>Resolves an explicitly granted write capability.</summary>
    /// <param name="name">Opaque SQL profile name, or null.</param>
    /// <returns>The registered capability, or null for unconfigured output.</returns>
    /// <exception cref="UnauthorizedAccessException">No matching write capability exists.</exception>
    internal ParquetEncryptionWriteOptions? ParquetWriteEncryption(string? name)
    {
        if (name is null)
        {
            return null;
        }

        return _parquetEncryption.TryGetValue(name, out var profile) && profile.Write is { } write
            ? write
            : throw new UnauthorizedAccessException("The host has not granted the requested Parquet write encryption profile.");
    }
}
