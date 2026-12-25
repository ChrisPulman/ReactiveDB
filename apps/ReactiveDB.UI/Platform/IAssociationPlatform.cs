// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Platform;

/// <summary>Changes the current user's file association on one operating system.</summary>
internal interface IAssociationPlatform
{
    /// <summary>Makes this application the default handler.</summary>
    /// <param name="cancellationToken">Stops before the next change.</param>
    /// <returns>The outcome.</returns>
    Task<AssociationResult> RegisterAsync(CancellationToken cancellationToken);

    /// <summary>Removes only what registration created.</summary>
    /// <param name="cancellationToken">Stops before the next change.</param>
    /// <returns>The outcome.</returns>
    Task<AssociationResult> UnregisterAsync(CancellationToken cancellationToken);
}
