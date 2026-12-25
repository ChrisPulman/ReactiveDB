// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.UI.Platform;

/// <summary>Reports that the operating system has no supported association mechanism.</summary>
internal sealed class UnsupportedAssociation : IAssociationPlatform
{
    /// <summary>The only result this platform reports.</summary>
    private static readonly AssociationResult Result = new(
        AssociationState.Unsupported,
        "File associations are not supported on this operating system.");

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<AssociationResult> RegisterAsync(CancellationToken cancellationToken) => Task.FromResult(Result);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<AssociationResult> UnregisterAsync(CancellationToken cancellationToken) => RegisterAsync(cancellationToken);
}
