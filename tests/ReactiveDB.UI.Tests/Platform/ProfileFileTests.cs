// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using ReactiveDB.UI.Platform;

namespace ReactiveDB.UI.Tests.Platform;

/// <summary>Changes the same file of a profile from several windows at once.</summary>
public sealed class ProfileFileTests
{
    /// <summary>File of the profile.</summary>
    private const string FileName = "list.txt";

    /// <summary>Windows that write.</summary>
    private const int Writers = 2;

    /// <summary>Changes of each window.</summary>
    private const int Changes = 60;

    /// <summary>Another window can replace content while keeping the same file time.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsChangesWithTheSameTimestamp()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File(FileName);
        await File.WriteAllTextAsync(path, "first");
        var written = File.GetLastWriteTimeUtc(path);
        var file = Open(path);
        await Assert.That(file.TryRead(out var first)).IsTrue();
        await Assert.That(first).IsEqualTo("first");

        await File.WriteAllTextAsync(path, "other");
        File.SetLastWriteTimeUtc(path, written);

        await Assert.That(file.TryRead(out var other)).IsTrue();
        await Assert.That(other).IsEqualTo("other");
    }

    /// <summary>Two windows that change the file at the same time lose nothing of each other.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ChangesOfTwoWindowsAreKept()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File(FileName);
        await File.WriteAllTextAsync(path, string.Empty);
        var writers = new Task[Writers];
        for (var writer = 0; writer < Writers; writer++)
        {
            writers[writer] = WriteAsync(path, (char)('a' + writer));
        }

        await Task.WhenAll(writers);
        var lines = (await File.ReadAllTextAsync(path)).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        await Assert.That(lines.Length).IsEqualTo(Writers * Changes);
        await Assert.That(new HashSet<string>(lines).Count).IsEqualTo(Writers * Changes);

        static async Task WriteAsync(string path, char name)
        {
            // Each window has its own object, which holds its own handle of the lock file as another process does.
            var file = Open(path);
            for (var change = 0; change < Changes; change++)
            {
                var line = $"{name}{change}\n";
                _ = await file.ChangeAsync(content => content + line, line);
            }
        }
    }

    /// <summary>A window that never lets go of the profile delays a change, but does not stop the application. The change is stored with the next one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HeldProfileDoesNotBlock()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File(FileName);
        await File.WriteAllTextAsync(path, "0");
        var file = Open(path);
        await using (await ProfileLock.EnterAsync(directory.Path))
        {
            await Assert.That(async () => await file.ChangeAsync(static content => $"{content}1", "x")).Throws<IOException>();
            await Assert.That(await File.ReadAllTextAsync(path)).IsEqualTo("0");
        }

        await Assert.That(await file.ChangeAsync(static content => $"{content}2", "x")).IsEqualTo("012");
        await Assert.That(await File.ReadAllTextAsync(path)).IsEqualTo("012");
    }

    /// <summary>Creates the file object of one window.</summary>
    /// <param name="path">File.</param>
    /// <returns>File object.</returns>
    private static ProfileFile<string> Open(string path) => new(path, Encoding.UTF8.GetString, Encoding.UTF8.GetBytes);
}
