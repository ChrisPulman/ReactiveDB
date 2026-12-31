// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>Resolves the secrets that an extension declares and the host grants.</summary>
[System.Diagnostics.DebuggerDisplay("Secrets")]
public sealed class ExtensionSecretAccess
{
    /// <summary>Extension identity for errors.</summary>
    private readonly string _extension;

    /// <summary>Resolvers of the declared and granted names.</summary>
    private readonly ImmutableDictionary<string, ExtensionSecretResolver> _granted;

    /// <summary>Initializes a new instance of the <see cref="ExtensionSecretAccess"/> class.</summary>
    /// <param name="extension">Extension identity.</param>
    /// <param name="declared">Names declared by the extension.</param>
    /// <param name="policy">Host grants.</param>
    /// <exception cref="ExtensionException">The host does not grant a declared name.</exception>
    internal ExtensionSecretAccess(string extension, IEnumerable<string> declared, ExtensionHostPolicy policy)
    {
        _extension = extension;
        var granted = ImmutableDictionary.CreateBuilder<string, ExtensionSecretResolver>(StringComparer.Ordinal);
        foreach (var name in declared)
        {
            granted[name] = policy.Secrets.GetValueOrDefault(name) ?? throw Denied(name);
        }

        _granted = granted.ToImmutable();
    }

    /// <summary>Reads the current value of a declared secret.</summary>
    /// <param name="name">Declared name.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>The secret. Do not log or store it.</returns>
    /// <exception cref="ExtensionException">The secret is not declared or its lookup failed. The error does not contain the reason of the store.</exception>
    public async ValueTask<string> GetAsync(string name, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var resolve = _granted.GetValueOrDefault(name) ?? throw Denied(name);
        cancellationToken.ThrowIfCancellationRequested();
        string? secret = null;
        try
        {
            secret = await resolve(name, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception)
        {
            cancellationToken.ThrowIfCancellationRequested();
        }

        return secret ?? throw new ExtensionException(ExtensionErrorCode.SecretDenied, _extension, ExtensionPhase.Execution, $"The host could not supply secret '{name}'.");
    }

    /// <summary>Creates the refusal for a name.</summary>
    /// <param name="name">Requested name.</param>
    /// <returns>Refusal.</returns>
    private ExtensionException Denied(string name) =>
        new(ExtensionErrorCode.SecretDenied, _extension, ExtensionPhase.Activation, $"Secret '{name}' must be declared by the extension and granted by the host policy.");
}
