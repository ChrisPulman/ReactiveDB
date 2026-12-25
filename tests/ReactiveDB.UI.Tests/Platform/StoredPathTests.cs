// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Platform;

namespace ReactiveDB.UI.Tests.Platform;

/// <summary>Verifies that one file has one path, however its name was typed.</summary>
public sealed class StoredPathTests
{
    /// <summary>Name that differs from another one in case only.</summary>
    private const string Lower = "shop.dbrx";

    /// <summary>Every existing part of a path gets its stored name, and the rest stays as it was typed.</summary>
    /// <param name="typed">Path in the folder of the test.</param>
    /// <param name="stored">Expected path in that folder.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("data/SHOP.dbrx", "Data/Shop.dbrx")]
    [Arguments("DATA/new.dbrx", "Data/new.dbrx")]
    [Arguments("other/Folder/x.csv", "other/Folder/x.csv")]
    [Arguments("Data/Shop.dbrx", "Data/Shop.dbrx")]
    public async Task NamesAreReadFromFolders(string typed, string stored)
    {
        using var directory = new TemporaryDirectory();
        var root = StoredPath.Read(directory.Path);
        _ = Directory.CreateDirectory(directory.File("Data"));
        await File.WriteAllTextAsync(directory.File("Data/Shop.dbrx"), string.Empty);
        await Assert.That(StoredPath.Read(Path.GetFullPath(directory.File(typed)))).IsEqualTo(Path.GetFullPath(stored, root));
    }

    /// <summary>Where names can differ in case only, the typed one is kept.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExactNameIsPreferred()
    {
        using var directory = new TemporaryDirectory();
        await File.WriteAllTextAsync(directory.File("Shop.dbrx"), string.Empty);
        await File.WriteAllTextAsync(directory.File(Lower), string.Empty);
        var isCaseSensitive = Directory.GetFiles(directory.Path).Length > 1;
        await Assert.That(Path.GetFileName(StoredPath.Read(directory.File(Lower)))).IsEqualTo(isCaseSensitive ? Lower : "Shop.dbrx");
        await Assert.That(await StoredPath.FullAsync($"{directory.Path}{Path.DirectorySeparatorChar}")).IsEqualTo(await StoredPath.FullAsync(directory.Path));
    }
}
