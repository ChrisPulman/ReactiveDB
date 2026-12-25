// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Features.Links;

/// <summary>Which certificate is written to a file.</summary>
internal enum CertificateExport
{
    /// <summary>The authority without its private key.</summary>
    Authority = 0,

    /// <summary>The authority with its private key.</summary>
    AuthorityKey = 1,

    /// <summary>This computer with its private key.</summary>
    ServerKey = 2,
}
