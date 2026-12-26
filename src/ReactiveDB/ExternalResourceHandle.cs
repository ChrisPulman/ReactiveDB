// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>An opaque, host-owned resource generation and idempotency identity.</summary>
[System.Diagnostics.DebuggerDisplay("{Type}: {Generation}")]
public sealed class ExternalResourceHandle
{
    /// <summary>Initializes a new instance of the <see cref="ExternalResourceHandle"/> class.</summary>
    /// <param name="type">Trusted provider name.</param>
    /// <param name="owner">Host owner.</param>
    /// <param name="payload">Trusted provider payload.</param>
    internal ExternalResourceHandle(string type, string owner, string payload)
    {
        Type = type;
        Owner = owner;
        Payload = payload;
    }

    /// <summary>Gets the trusted provider type.</summary>
    public string Type { get; }

    /// <summary>Gets the owner approved during provisioning.</summary>
    public string Owner { get; }

    /// <summary>Gets the identity of this particular resource generation.</summary>
    public Guid Generation { get; } = Guid.NewGuid();

    /// <summary>Gets the stable teardown operation identity, reused on retries.</summary>
    public Guid OperationId { get; } = Guid.NewGuid();

    /// <summary>Gets the payload owned by the trusted provider.</summary>
    internal string Payload { get; }
}
