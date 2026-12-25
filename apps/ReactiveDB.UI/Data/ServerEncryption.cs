// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data;

/// <summary>How the connection to a database server is protected.</summary>
internal enum ServerEncryption
{
    /// <summary>The provider decides. PostgreSQL and MySQL encrypt when the server can, and SQL Server requires a trusted certificate.</summary>
    Automatic = 0,

    /// <summary>Nothing is encrypted.</summary>
    None = 1,

    /// <summary>The connection is encrypted, but the server certificate is not checked.</summary>
    Required = 2,

    /// <summary>The connection is encrypted, and the certificate must be trusted and match the host name.</summary>
    Verified = 3,
}
