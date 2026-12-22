// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks file grants when the granted directory is replaced after authorization.</summary>
public sealed class FileGrantReplacementTests
{
    /// <summary>Rejects a replacement link for direct paths and literal or wildcard input resolution.</summary>
    /// <param name="path">Path relative to the original grant.</param>
    /// <param name="direct">Whether to resolve directly instead of expanding input patterns.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("external.csv", true)]
    [Arguments("external.csv", false)]
    [Arguments("*.csv", false)]
    public async Task ReplacedRootLinkIsRejected(string path, bool direct)
    {
        using var root = new TransferRoot();
        using var outside = new TransferRoot();
        await File.WriteAllTextAsync(outside.Combine("external.csv"), "external");
        var grant = SqlFileAccess.Grant(root.Path)!;
        var original = $"{root.Path}-original";
        Directory.Move(root.Path, original);
        var replaced = false;
        try
        {
            _ = Directory.CreateSymbolicLink(root.Path, outside.Path);
            replaced = true;
            if (direct)
            {
                await Assert.That(() => grant.Resolve(path)).Throws<UnauthorizedAccessException>();
            }
            else
            {
                await Assert.That(() => SqlFilePatterns.Resolve(grant, [path], CancellationToken.None)).Throws<UnauthorizedAccessException>();
            }
        }
        finally
        {
            if (replaced)
            {
                Directory.Delete(root.Path);
            }

            Directory.Move(original, root.Path);
        }
    }
}
