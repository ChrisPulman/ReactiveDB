// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Platform;

/// <summary>Keeps passwords in a facility of the operating system that protects them with the account of the user.</summary>
internal interface IPasswordVault
{
    /// <summary>Gets what the operating system calls the facility.</summary>
    string Name { get; }

    /// <summary>Stores or replaces a password.</summary>
    /// <param name="account">Name of the connection.</param>
    /// <param name="password">Password.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>Whether the password is stored.</returns>
    Task<bool> SaveAsync(string account, string password, CancellationToken cancellationToken);

    /// <summary>Reads a password.</summary>
    /// <param name="account">Name of the connection.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The password, or null when none is stored.</returns>
    Task<string?> ReadAsync(string account, CancellationToken cancellationToken);

    /// <summary>Removes a password.</summary>
    /// <param name="account">Name of the connection.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>Completion of the removal.</returns>
    Task RemoveAsync(string account, CancellationToken cancellationToken);
}
