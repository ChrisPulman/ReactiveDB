// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Sanitized catalog activation outcome.</summary>
internal enum ExtensionCatalogFailure
{
    /// <summary>No failure.</summary>
    None = 0,
    /// <summary>Host policy rejected activation.</summary>
    PolicyDenied = 1,
    /// <summary>Activation failed without exposing exception details.</summary>
    ActivationFailed = 2,
    /// <summary>The memory or concurrency limit of the host was exhausted.</summary>
    ResourceLimit = 3,
}
