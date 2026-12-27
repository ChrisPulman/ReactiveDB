// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Registers host-owned encryption capabilities for SQL Parquet operations.</summary>
public static class ParquetEncryptionExtensions
{
    /// <summary>Host registration on an in-memory database.</summary>
    /// <param name="database">Owning handle.</param>
    extension(Database database)
    {
        /// <summary>Registers or replaces a profile on this database handle. Registrations are not persisted.</summary>
        /// <param name="name">Opaque name referenced by ENCRYPTION_CONFIG.</param>
        /// <param name="read">Optional read capability.</param>
        /// <param name="write">Optional write capability.</param>
        /// <exception cref="ArgumentNullException">The database is null.</exception>
        /// <exception cref="ArgumentException">The name or capabilities are invalid.</exception>
        public void RegisterParquetEncryption(string name, ParquetEncryptionReadOptions? read, ParquetEncryptionWriteOptions? write)
        {
            ArgumentNullException.ThrowIfNull(database);
            database.Current.Session.RegisterParquetEncryption(name, read, write);
        }

    }

    /// <summary>Host registration on a persistent database handle.</summary>
    /// <param name="database">Owning handle.</param>
    extension(DatabaseFile database)
    {
        /// <summary>Registers or replaces a profile on this file handle. Registrations are not persisted.</summary>
        /// <param name="name">Opaque name referenced by ENCRYPTION_CONFIG.</param>
        /// <param name="read">Optional read capability.</param>
        /// <param name="write">Optional write capability.</param>
        /// <exception cref="ArgumentNullException">The database is null.</exception>
        /// <exception cref="ArgumentException">The name or capabilities are invalid.</exception>
        public void RegisterParquetEncryption(string name, ParquetEncryptionReadOptions? read, ParquetEncryptionWriteOptions? write)
        {
            ArgumentNullException.ThrowIfNull(database);
            database.Current.Session.RegisterParquetEncryption(name, read, write);
        }
    }
}
