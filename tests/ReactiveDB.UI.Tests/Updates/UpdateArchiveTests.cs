// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Formats.Tar;
using System.IO.Compression;
using ReactiveDB.UI.Updates;

namespace ReactiveDB.UI.Tests.Updates;

/// <summary>Exercises archive extraction with hostile and ordinary release files.</summary>
public sealed class UpdateArchiveTests
{
    /// <summary>Windows release archive filename.</summary>
    private const string ZipName = "update.zip";

    /// <summary>Private archive extraction directory.</summary>
    private const string StagingName = "staging";

    /// <summary>Windows target used in path validation tests.</summary>
    private const string WindowsRuntime = "win-x64";

    /// <summary>Unix mode bit position in ZIP external attributes.</summary>
    private const int UnixModeShift = 16;

    /// <summary>Executable bytes used to verify faithful extraction.</summary>
    private static readonly byte[] Payload = "test"u8.ToArray();

    /// <summary>Windows releases retain their package directory.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ExtractsWindowsPackage()
    {
        using var directory = new TemporaryDirectory();
        var archive = directory.File(ZipName);
        await using (var zip = await ZipFile.OpenAsync(archive, ZipArchiveMode.Create, CancellationToken.None))
        {
            await using var writer = new StreamWriter(await zip.CreateEntry("ReactiveDB/ReactiveDB.UI.exe").OpenAsync(CancellationToken.None));
            await writer.WriteAsync("application");
        }

        var staging = Directory.CreateDirectory(directory.File(StagingName)).FullName;
        UpdateArchive.Extract(archive, staging + Path.DirectorySeparatorChar, WindowsRuntime);
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(staging, "ReactiveDB", "ReactiveDB.UI.exe"))).IsEqualTo("application");
    }

    /// <summary>Exercises the nested macOS executable through both replacement strategies.</summary>
    /// <param name="journal">Force per-file recovery.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task BundleSurvivesLaunchAndRollback(bool journal)
    {
        const string bundle = "ReactiveDB.app";
        const string program = "Contents/MacOS/ReactiveDB.UI";
        const UnixFileMode mode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        using var directory = new TemporaryDirectory();
        var root = directory.File(bundle);
        var executable = Path.Combine(root, program);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(executable)!);
        await File.WriteAllTextAsync(executable, "previous");
        var archive = directory.File("bundle.tar.gz");
        await using (var file = File.Create(archive))
        await using (var gzip = new GZipStream(file, CompressionMode.Compress))
        await using (var tar = new TarWriter(gzip))
        await using (var content = new MemoryStream(Payload))
        {
            await tar.WriteEntryAsync(new PaxTarEntry(TarEntryType.RegularFile, $"{bundle}/{program}") { DataStream = content, Mode = mode }, CancellationToken.None);
        }

        Replacement.Apply(root, new("2.0.0", archive, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(await File.ReadAllBytesAsync(archive)))), "osx-arm64", null, journal);
        await Assert.That(Replacement.Recover(root)).IsFalse();
        await Assert.That(await File.ReadAllBytesAsync(executable)).IsEquivalentTo(Payload);
        if (!OperatingSystem.IsWindows())
        {
            await Assert.That(File.GetUnixFileMode(executable)).IsEqualTo(mode);
        }

        await Assert.That(Replacement.Recover(root)).IsTrue();
        await Assert.That(await File.ReadAllTextAsync(executable)).IsEqualTo("previous");
        await Assert.That(Replacement.Pending(root)).IsFalse();
    }

    /// <summary>Paths cannot escape or alias the package directory.</summary>
    /// <param name="name">Hostile archive entry.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("ReactiveDB/../../outside")]
    [Arguments("/ReactiveDB/file")]
    [Arguments("ReactiveDB/file:stream")]
    [Arguments("ReactiveDB/dir\\file")]
    [Arguments("ReactiveDB/file.")]
    [Arguments("Other/file")]
    public async Task RejectsUnsafeZipPaths(string name)
    {
        using var directory = new TemporaryDirectory();
        var archive = directory.File(ZipName);
        await using (var zip = await ZipFile.OpenAsync(archive, ZipArchiveMode.Create, CancellationToken.None))
        {
            _ = zip.CreateEntry(name);
        }

        var staging = Directory.CreateDirectory(directory.File(StagingName)).FullName;
        await Assert.That(() => UpdateArchive.Extract(archive, staging, WindowsRuntime)).Throws<InvalidDataException>();
        await Assert.That(File.Exists(directory.File("outside"))).IsFalse();
    }

    /// <summary>ZIP symlinks are rejected even on Windows.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsZipLinks()
    {
        using var directory = new TemporaryDirectory();
        var archive = directory.File(ZipName);
        await using (var zip = await ZipFile.OpenAsync(archive, ZipArchiveMode.Create, CancellationToken.None))
        {
            zip.CreateEntry("ReactiveDB/link").ExternalAttributes = 0xA1FF << UnixModeShift;
        }

        var staging = Directory.CreateDirectory(directory.File(StagingName)).FullName;
        await Assert.That(() => UpdateArchive.Extract(archive, staging, WindowsRuntime)).Throws<InvalidDataException>();
    }

    /// <summary>TAR links cannot redirect extraction.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsTarLinks()
    {
        using var directory = new TemporaryDirectory();
        var archive = directory.File("update.tar.gz");
        await using (var file = File.Create(archive))
        await using (var gzip = new GZipStream(file, CompressionMode.Compress))
        await using (var tar = new TarWriter(gzip))
        {
            await tar.WriteEntryAsync(new PaxTarEntry(TarEntryType.SymbolicLink, "ReactiveDB/link") { LinkName = "../../outside" }, CancellationToken.None);
        }

        var staging = Directory.CreateDirectory(directory.File(StagingName)).FullName;
        await Assert.That(() => UpdateArchive.Extract(archive, staging, "linux-x64")).Throws<InvalidDataException>();
    }

    /// <summary>TAR files preserve executable permission bits on Unix.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ExtractsTarExecutable()
    {
        using var directory = new TemporaryDirectory();
        var archive = directory.File("update.tar.gz");
        const UnixFileMode Mode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute;
        await using (var file = File.Create(archive))
        await using (var gzip = new GZipStream(file, CompressionMode.Compress))
        await using (var tar = new TarWriter(gzip))
        await using (var content = new MemoryStream(Payload))
        {
            await tar.WriteEntryAsync(new PaxTarEntry(TarEntryType.RegularFile, "ReactiveDB/ReactiveDB.UI") { DataStream = content, Mode = Mode }, CancellationToken.None);
        }

        var staging = Directory.CreateDirectory(directory.File(StagingName)).FullName;
        UpdateArchive.Extract(archive, staging, "linux-arm64");
        var executable = Path.Combine(staging, "ReactiveDB", "ReactiveDB.UI");
        await Assert.That(await File.ReadAllBytesAsync(executable)).IsEquivalentTo(Payload);
        await Assert.That(File.Exists(Path.Combine(staging, ".archive.tmp"))).IsFalse();
        if (!OperatingSystem.IsWindows())
        {
            await Assert.That(File.GetUnixFileMode(executable)).IsEqualTo(Mode);
        }
    }

    /// <summary>Case aliases never overwrite an earlier entry.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsDuplicatePaths()
    {
        using var directory = new TemporaryDirectory();
        var archive = directory.File(ZipName);
        await using (var zip = await ZipFile.OpenAsync(archive, ZipArchiveMode.Create, CancellationToken.None))
        {
            _ = zip.CreateEntry("ReactiveDB/file");
            _ = zip.CreateEntry("ReactiveDB/FILE");
        }

        var staging = Directory.CreateDirectory(directory.File(StagingName)).FullName;
        await Assert.That(() => UpdateArchive.Extract(archive, staging, "win-arm64")).Throws<InvalidDataException>();
    }
}
