// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Features.Links;

/// <summary>How the certificates of this computer are replaced.</summary>
internal enum CertificateAction
{
    /// <summary>A new certificate from the present authority.</summary>
    Renew = 0,

    /// <summary>A new authority and a new certificate.</summary>
    Create = 1,

    /// <summary>Certificates from files.</summary>
    Import = 2,
}
