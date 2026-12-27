// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reports that a database cannot be opened or rotated with the supplied keys. It never contains key or stored data.</summary>
public sealed class DatabaseKeyException : InvalidOperationException
{
    /// <summary>Initializes a new instance of the <see cref="DatabaseKeyException"/> class.</summary>
    public DatabaseKeyException()
        : this("The database key is missing or incorrect.")
    {
    }

    /// <summary>Initializes a new instance of the <see cref="DatabaseKeyException"/> class.</summary>
    /// <param name="message">Description without key or stored data.</param>
    public DatabaseKeyException(string? message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="DatabaseKeyException"/> class.</summary>
    /// <param name="message">Description without key or stored data.</param>
    /// <param name="innerException">Underlying failure.</param>
    public DatabaseKeyException(string? message, Exception? innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Creates the failure for an encrypted file opened without keys.</summary>
    /// <returns>The failure to throw.</returns>
    internal static DatabaseKeyException Required() => new("The database is encrypted. Open it with a key provider.");

    /// <summary>Creates the failure for a plaintext file where encryption was demanded.</summary>
    /// <returns>The failure to throw.</returns>
    internal static DatabaseKeyException NotEncrypted() => new("A key provider was supplied, but the file is not an encrypted ReactiveDB file.");

    /// <summary>Creates the failure for an unavailable wrapping key.</summary>
    /// <returns>The failure to throw.</returns>
    internal static DatabaseKeyException Unavailable() => new("The key provider did not supply the required wrapping key.");

    /// <summary>Creates the failure for an envelope that does not authenticate.</summary>
    /// <returns>The failure to throw.</returns>
    internal static DatabaseKeyException Rejected() => new("The wrapping key is incorrect or the key envelope was modified.");
}
