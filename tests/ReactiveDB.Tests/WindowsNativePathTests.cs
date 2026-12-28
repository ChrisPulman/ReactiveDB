// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks portable native Windows path conversion and real barriers beyond MAX_PATH.</summary>
public sealed class WindowsNativePathTests
{
    /// <summary>Normalizes local and network paths while preserving existing device namespaces.</summary>
    /// <param name="path">Absolute Windows path.</param>
    /// <param name="expected">Expected native path.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(@"C:\journal\data.bin", @"\\?\C:\journal\data.bin")]
    [Arguments("C:/journal/data.bin", @"\\?\C:\journal\data.bin")]
    [Arguments(@"\\server\share\journal\data.bin", @"\\?\UNC\server\share\journal\data.bin")]
    [Arguments("//server/share/journal/data.bin", @"\\?\UNC\server\share\journal\data.bin")]
    [Arguments(@"\\?\C:\journal\data.bin", @"\\?\C:\journal\data.bin")]
    [Arguments(@"\\?\UNC\server\share\data.bin", @"\\?\UNC\server\share\data.bin")]
    [Arguments(@"\\.\C:\journal\data.bin", @"\\.\C:\journal\data.bin")]
    public async Task ConvertsAbsolutePaths(string path, string expected) =>
        await Assert.That(WindowsNativePath.FromFullPath(path)).IsEqualTo(expected);

    /// <summary>Converts long drive and network paths without truncation.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ConvertsLongPaths()
    {
        const int componentLength = 64;
        const int depth = 5;
        var suffix = string.Join('\\', Enumerable.Repeat(new string('x', componentLength), depth)) + @"\journal.bin";
        await Assert.That(WindowsNativePath.FromFullPath(@"C:\" + suffix)).IsEqualTo(@"\\?\C:\" + suffix);
        await Assert.That(WindowsNativePath.FromFullPath(@"\\server\share\" + suffix)).IsEqualTo(@"\\?\UNC\server\share\" + suffix);
    }

    /// <summary>Commits and recovers a database whose journal paths exceed the legacy Windows limit.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task FlushesLongJournalPath()
    {
        const int componentLength = 100;
        const int legacyLimit = 260;
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var directory = Path.Combine(root.FullName, new('a', componentLength), new('b', componentLength), new('c', componentLength));
            _ = Directory.CreateDirectory(directory);
            var file = Path.Combine(directory, "long.dbrx");
            await Assert.That(file.Length).IsGreaterThan(legacyLimit);
            await using (var database = await DatabaseFile.OpenAsync(file, new(), CancellationToken.None))
            {
                _ = await database.ExecuteSqlAsync("CREATE TABLE durable (id INTEGER PRIMARY KEY)", CancellationToken.None);
            }

            await using var recovered = await DatabaseFile.OpenAsync(file, new(), CancellationToken.None);
            await Assert.That(recovered.Current.Version).IsEqualTo(1L);
        }
        finally
        {
            root.Delete(true);
        }
    }
}
