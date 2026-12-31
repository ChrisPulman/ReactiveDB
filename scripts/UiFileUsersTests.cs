// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.Versioning;
using TUnit.Core.Enums;

namespace ReactiveDB.Verification;

/// <summary>Tests the search for programs that Windows Installer would close.</summary>
[RunOn(OS.Windows)]
[SupportedOSPlatform("windows")]
public sealed class UiFileUsersTests
{
    /// <summary>Finds this process only while it has one of the files open.</summary>
    /// <returns>Completion of the assertions.</returns>
    [Test]
    public async Task FindsProgramWithOpenFileAsync()
    {
        var folder = Directory.CreateTempSubdirectory("reactivedb-file-users-");
        try
        {
            string[] paths = [Path.Combine(folder.FullName, "free.txt"), Path.Combine(folder.FullName, "open.txt")];
            foreach (var path in paths)
            {
                await File.WriteAllTextAsync(path, path);
            }

            await using (File.OpenRead(paths[1]))
            {
                await Assert.That(Array.ConvertAll(UiFileUsers.Read(paths), static program => program.Id)).Contains(Environment.ProcessId);
                await Assert.That(Array.ConvertAll(UiFileUsers.Read([paths[0]]), static program => program.Id)).DoesNotContain(Environment.ProcessId);
            }

            await Assert.That(Array.ConvertAll(UiFileUsers.Read(paths), static program => program.Id)).DoesNotContain(Environment.ProcessId);
        }
        finally
        {
            await DirectoryCleanup.DeleteAsync(folder);
        }
    }
}
