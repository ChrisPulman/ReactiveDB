// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Stable reason for a refused or failed extension operation.</summary>
public enum ExtensionErrorCode
{
    /// <summary>No reason was supplied.</summary>
    Unspecified = 0,

    /// <summary>The host policy does not grant a required capability.</summary>
    CapabilityDenied = 1,

    /// <summary>The memory or concurrency limit of the host policy is exhausted.</summary>
    ResourceLimit = 2,

    /// <summary>The activation callback failed.</summary>
    ActivationFailed = 3,

    /// <summary>A binding or execution callback failed.</summary>
    ExecutionFailed = 4,

    /// <summary>The activated functions differ from the declared exports.</summary>
    ExportMismatch = 5,

    /// <summary>The build does not register the extension.</summary>
    NotBundled = 6,

    /// <summary>The extension is registered but not active.</summary>
    NotLoaded = 7,

    /// <summary>The extension does not declare storage, or is older than a stored object.</summary>
    StorageVersionUnsupported = 8,

    /// <summary>The host disabled an experimental capability.</summary>
    ExperimentalDisabled = 9,

    /// <summary>A path is outside the granted roots, passes through a link or needs write authority.</summary>
    PathDenied = 10,

    /// <summary>An endpoint or redirect is not granted.</summary>
    EndpointDenied = 11,

    /// <summary>A secret is not declared, not granted or not available.</summary>
    SecretDenied = 12,

    /// <summary>Two sketches have different merge contracts.</summary>
    SketchIncompatible = 13,
}
