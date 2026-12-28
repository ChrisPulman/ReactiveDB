// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Shares one set of certificates between the link tests. On macOS each import creates a keychain, and many at once stall the system service.</summary>
public static class SharedLinkCertificates
{
    /// <summary>Certificates created by the first test that needs them.</summary>
    private static readonly Lazy<DatabaseLinkTests.Certificates> Shared = new(static () => new(TimeProvider.System));

    /// <summary>Gets the certificates. Tests must not dispose them.</summary>
    internal static DatabaseLinkTests.Certificates Value => Shared.Value;

    /// <summary>Removes the imported keys after the last test.</summary>
    [After(TestSession)]
    public static void Release()
    {
        if (Shared.IsValueCreated)
        {
            Shared.Value.Dispose();
        }
    }
}
