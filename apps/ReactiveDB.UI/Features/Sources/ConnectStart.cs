// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.State.Sources;

namespace ReactiveDB.UI.Features.Sources;

/// <summary>First values of the connection form.</summary>
internal sealed record ConnectStart
{
    /// <summary>Gets the known server, or null for a new one.</summary>
    internal ServerAddress? Address { get; init; }

    /// <summary>Gets the name of the saved connection, or an empty string.</summary>
    internal string Name { get; init; } = string.Empty;

    /// <summary>Gets a value indicating whether the operating system keeps the password.</summary>
    internal bool KeepsPassword { get; init; }

    /// <summary>Gets a value indicating whether the form only saves the connection.</summary>
    internal bool OnlySaves { get; init; }

    /// <summary>Gets the reason that an earlier attempt failed, or an empty string.</summary>
    internal string Failure { get; init; } = string.Empty;

    /// <summary>Gets a value indicating whether the user has continued with something else since the earlier attempt started. The form then takes no key that is typed at this moment.</summary>
    internal bool IsLate { get; init; }
}
