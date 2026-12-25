// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Platform;

namespace ReactiveDB.UI.Tests.Features.Sources;

/// <summary>A password facility that knows one password for every connection.</summary>
/// <param name="stored">Password.</param>
internal sealed class FakeVault(string stored) : IPasswordVault
{
    /// <inheritdoc/>
    public string Name => "the test";

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<bool> SaveAsync(string account, string password, CancellationToken cancellationToken) => Task.FromResult(true);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<string?> ReadAsync(string account, CancellationToken cancellationToken) => Task.FromResult<string?>(stored);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task RemoveAsync(string account, CancellationToken cancellationToken) => Task.CompletedTask;
}
