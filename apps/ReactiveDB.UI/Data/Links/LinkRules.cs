// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Links;

/// <summary>What a link server offers and to whom, at one moment. A running server replaces it as a whole, so a change applies to the next request.</summary>
internal sealed class LinkRules
{
    /// <summary>Clients by fingerprint.</summary>
    private readonly Dictionary<string, SharedClient> _clients = [];

    /// <summary>Operations in the order of the owner.</summary>
    private readonly SharedOperation[] _operations;

    /// <summary>Initializes a new instance of the <see cref="LinkRules"/> class.</summary>
    /// <param name="operations">Every operation.</param>
    /// <param name="clients">Every client.</param>
    internal LinkRules(IReadOnlyList<SharedOperation> operations, IReadOnlyList<SharedClient> clients)
    {
        _operations = [.. operations];
        foreach (var client in clients)
        {
            _clients[client.Fingerprint] = client;
        }
    }

    /// <summary>Finds a client whose access was not withdrawn.</summary>
    /// <param name="fingerprint">Fingerprint of its certificate.</param>
    /// <returns>The client, or null.</returns>
    internal SharedClient? Client(string fingerprint) => _clients.GetValueOrDefault(fingerprint) is { IsRevoked: false } client ? client : null;

    /// <summary>Finds an operation that clients can run now.</summary>
    /// <param name="name">Operation name.</param>
    /// <returns>The operation, or null.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal SharedOperation? Operation(string name) => Array.Find(_operations, operation => operation.IsEnabled && operation.Name == name);

    /// <summary>Lists what a client can run.</summary>
    /// <param name="client">Client.</param>
    /// <returns>Its operations.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal SharedOperation[] For(SharedClient client) => Array.FindAll(_operations, operation => operation.IsEnabled && client.CanRun(operation.Name));
}
