// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reads one secret from the host's secret store.</summary>
/// <param name="name">Granted secret name.</param>
/// <param name="cancellationToken">Cancels the lookup.</param>
/// <returns>The current secret. The engine does not store it.</returns>
public delegate ValueTask<string> ExtensionSecretResolver(string name, CancellationToken cancellationToken);
