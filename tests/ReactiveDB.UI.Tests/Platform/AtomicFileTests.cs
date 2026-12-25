// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Platform;

namespace ReactiveDB.UI.Tests.Platform;

/// <summary>Checks that files are replaced on Windows, where a file cannot be moved over one that a program has open.</summary>
public sealed class AtomicFileTests
{
    /// <summary>Attempts before the other program closes its file.</summary>
    private const int Waits = 3;

    /// <summary>Name of the moved folder.</summary>
    private const string Moved = "files";

    /// <summary>Content of the replaced file.</summary>
    private const string Earlier = "old";

    /// <summary>Content of the new file.</summary>
    private const string Later = "new";

    /// <summary>A program that reads the file for a moment only delays the change.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WaitsForOtherProgram()
    {
        using var directory = new TemporaryDirectory();
        var (temporary, target) = await CreateAsync(directory);
        var reader = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.None);
        var attempts = 0;
        await AtomicFile.MoveAsync(temporary, target, (from, to) =>
        {
            attempts++;
            if (attempts == Waits)
            {
                reader.Dispose();
            }

            MoveLikeWindows(from, to);
        });
        await Assert.That(attempts).IsEqualTo(Waits);
        await Assert.That(await File.ReadAllTextAsync(target)).IsEqualTo(Later);
        await Assert.That(File.Exists(temporary)).IsFalse();
    }

    /// <summary>A file that stays open in another program is named with what to do, because Windows only says that access was denied.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NamesFileThatStaysOpen()
    {
        using var directory = new TemporaryDirectory();
        var (temporary, target) = await CreateAsync(directory);
        await using var reader = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.None);
        var error = await Assert.That(() => AtomicFile.MoveAsync(temporary, target, MoveLikeWindows)).Throws<IOException>();
        await Assert.That(error!.Message).IsEqualTo("'data.csv' cannot be written, because another program has it open. Close it there, then try again.");
    }

    /// <summary>A failure that no program causes is reported as it is.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OtherFailuresStay()
    {
        using var directory = new TemporaryDirectory();
        var (temporary, target) = await CreateAsync(directory);
        await Assert.That(() => AtomicFile.MoveAsync(temporary, target, static (_, _) => throw new UnauthorizedAccessException(Earlier))).Throws<UnauthorizedAccessException>().WithMessage(Earlier);
        await Assert.That(() => AtomicFile.MoveAsync(temporary, directory.File("missing/data.csv"))).Throws<DirectoryNotFoundException>();
        await Assert.That(await File.ReadAllTextAsync(target)).IsEqualTo(Earlier);
    }

    /// <summary>A folder is moved when nothing reads its files any more.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FoldersWaitForTheirFiles()
    {
        using var directory = new TemporaryDirectory();
        var folder = Directory.CreateDirectory(directory.File($"{Moved}.partial")).FullName;
        var file = Path.Combine(Directory.CreateDirectory(Path.Combine(folder, "inner")).FullName, "data.csv");
        await File.WriteAllTextAsync(file, Later);
        var reader = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None);
        var attempts = 0;
        await AtomicFile.MoveAsync(folder, directory.File(Moved), (from, to) =>
        {
            attempts++;
            if (attempts < Waits)
            {
                throw new UnauthorizedAccessException(from);
            }

            reader.Dispose();
            Directory.Move(from, to);
        });
        await Assert.That(await File.ReadAllTextAsync(directory.File($"{Moved}/inner/data.csv"))).IsEqualTo(Later);
    }

    /// <summary>Creates both files.</summary>
    /// <param name="directory">Folder.</param>
    /// <returns>Temporary file and the file to replace.</returns>
    private static async Task<(string Temporary, string Target)> CreateAsync(TemporaryDirectory directory)
    {
        var temporary = directory.File("data.csv.tmp");
        var target = directory.File("data.csv");
        await File.WriteAllTextAsync(temporary, Later);
        await File.WriteAllTextAsync(target, Earlier);
        return (temporary, target);
    }

    /// <summary>Moves a file like Windows does: not over one that a program has open. Linux and macOS replace such a file.</summary>
    /// <param name="from">Present path.</param>
    /// <param name="to">Final path.</param>
    /// <exception cref="UnauthorizedAccessException">The file at the final path is open.</exception>
    private static void MoveLikeWindows(string from, string to)
    {
        if (!OperatingSystem.IsWindows())
        {
            try
            {
                new FileStream(to, FileMode.Open, FileAccess.Read, FileShare.None).Dispose();
            }
            catch (IOException error)
            {
                throw new UnauthorizedAccessException("Access to the path is denied.", error);
            }
        }

        AtomicFile.Replace(from, to);
    }
}
