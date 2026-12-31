#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:property AllowUnsafeBlocks=true

#:package SafeSign.Formats
#:package SafeSign.Signing
#:package System.Security.Cryptography.Pkcs
#:package TUnit
#:project ../src/ReactiveDB/ReactiveDB.csproj

#:include ../apps/ReactiveDB.UI/Platform/MacBundle.cs
#:include ../apps/ReactiveDB.UI/Updates/UpdateArchive.cs

#:include DirectoryCleanup.cs
#:include PortablePdbIdentity.cs
#:include ReleaseProvenance.cs
#:include ReleaseScan.cs
#:include ReleaseScanTests.cs
#:include ReleaseSignatures.cs
#:include UiArchive.cs
#:include UiAssociationEvidence.cs
#:include UiAssociationEvidenceTests.cs
#:include UiAssociationFixture.cs
#:include UiCompoundEntry.cs
#:include UiCompoundFile.cs
#:include UiFile.cs
#:include UiFileUsers.cs
#:include UiFileUsersTests.cs
#:include UiImage.cs
#:include UiInstaller.cs
#:include UiInstallerBuilder.cs
#:include UiInstallerContent.cs
#:include UiInstallerDatabase.cs
#:include UiInstallerProvenance.cs
#:include UiInstallerSignature.cs
#:include UiInstallerSigner.cs
#:include UiInstallerTests.cs
#:include UiInstallerVersion.cs
#:include UiInstallerVersionTests.cs
#:include UiMacBundle.cs
#:include UiMacReport.cs
#:include UiMacSwitch.cs
#:include UiMacTests.cs
#:include UiManifestSignature.cs
#:include UiOpenSsl.cs
#:include UiProvenance.cs
#:include UiRelease.cs
#:include UiReleaseSigner.cs
#:include UiShellOpenEvidence.cs
#:include UiTestAuthority.cs
#:include UiTrust.cs
#:include UiWorkflowTests.cs

using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using SafeSign.Signing.Pe;

namespace ReactiveDB.Verification;

/// <summary>Packs, signs and verifies a small application with test certificates.</summary>
[DebuggerDisplay("{_work}")]
public sealed class TestUiRelease
{
    /// <summary>The version of the test release.</summary>
    private const string Version = "1.2.3-rc.4";

    /// <summary>A Windows package.</summary>
    private const string Windows = "win-x64";

    /// <summary>A Linux package.</summary>
    private const string Linux = "linux-x64";

    /// <summary>A macOS package.</summary>
    private const string Mac = "osx-arm64";

    /// <summary>The files of a macOS bundle: the program, its description and two icons.</summary>
    private const int BundleFiles = 4;

    /// <summary>The programs and libraries in both Windows packages.</summary>
    private const int ImageCount = 6;

    /// <summary>The library that already has a signature of its publisher.</summary>
    private const string SignedLibrary = "ReactiveDB/other.dll";

    /// <summary>The certificates of the release.</summary>
    private static readonly UiTestAuthority Authority = new();

    /// <summary>The certificates of another publisher.</summary>
    private static readonly UiTestAuthority Other = new();

    /// <summary>The working directory of one test.</summary>
    private DirectoryInfo _work = null!;

    /// <summary>Gets the directory with the unsigned archives.</summary>
    private string Unsigned => Path.Combine(_work.FullName, "unsigned");

    /// <summary>Gets the directory with the release.</summary>
    private string Signed => Path.Combine(_work.FullName, "signed");

    /// <summary>Gets the manifest file.</summary>
    private string Manifest => Path.Combine(Signed, UiRelease.GetManifest(Version));

    /// <summary>Gets the signature file.</summary>
    private string Signature => Path.Combine(Signed, UiRelease.GetSignature(Version));

    /// <summary>Creates the unsigned archives.</summary>
    /// <returns>The asynchronous setup.</returns>
    [Before(Test)]
    public async Task CreateAsync()
    {
        _work = Directory.CreateTempSubdirectory("reactivedb-ui-release-");
        _ = Directory.CreateDirectory(Unsigned);
        foreach (var runtime in UiRelease.Runtimes)
        {
            UiArchive.Write(Path.Combine(Unsigned, UiRelease.GetArchive(Version, runtime)), await CreateFilesAsync(runtime), runtime);
        }
    }

    /// <summary>Deletes the files of the test.</summary>
    /// <returns>The asynchronous cleanup.</returns>
    [After(Test)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task DeleteAsync() => DirectoryCleanup.DeleteAsync(_work);

    /// <summary>Accepts a complete release, with OpenSSL as a second opinion.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task AcceptsCompleteReleaseAsync()
    {
        await SignAsync();
        var images = UiProvenance.Verify(Unsigned, Signed, Version);
        foreach (var (_, file, signedHere) in images)
        {
            await Assert.That(signedHere).IsEqualTo(file.Name != SignedLibrary);
            await Assert.That(UiImage.HasSignature(file.Content)).IsTrue();
        }

        await Assert.That(images.Count).IsEqualTo(ImageCount);
        await Assert.That(await VerifyAsync()).Contains("CN=Test Signer");

        var trust = await WriteRootsAsync();
        await Assert.That(trust.Verify(await File.ReadAllBytesAsync(Manifest), await File.ReadAllBytesAsync(Signature), Authority.Pin)).Contains("CN=Test Clock");
        await UiOpenSsl.VerifyAsync(Manifest, Signature, Authority.Pin, trust);
    }

    /// <summary>Writes the manifest exactly as the updater expects it.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task WritesAgreedManifestAsync()
    {
        await SignAsync();
        var expected = new StringBuilder($$"""{"schema":1,"version":"{{Version}}","files":[""");
        foreach (var runtime in (string[])["win-x64", "win-arm64", "linux-x64", "linux-arm64", "osx-x64", "osx-arm64"])
        {
            var name = $"ReactiveDB.UI-{Version}-{runtime}.{(runtime.StartsWith("win", StringComparison.Ordinal) ? "zip" : "tar.gz")}";
            var content = await File.ReadAllBytesAsync(Path.Combine(Signed, name));
            _ = expected.Append($$"""{"rid":"{{runtime}}","name":"{{name}}","size":{{content.Length}},"sha256":"{{Convert.ToHexStringLower(SHA256.HashData(content))}}"},""");
        }

        expected.Length--;
        await Assert.That(Encoding.UTF8.GetString(await File.ReadAllBytesAsync(Manifest))).IsEqualTo(expected.Append("]}").ToString());
    }

    /// <summary>Keeps the permissions of programs and libraries in TAR archives.</summary>
    /// <param name="runtime">The runtime identifier.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments(Linux)]
    [Arguments(Mac)]
    public async Task KeepsPermissionsAsync(string runtime)
    {
        await SignAsync();
        foreach (var file in UiArchive.Read(Path.Combine(Signed, UiRelease.GetArchive(Version, runtime)), runtime))
        {
            await Assert.That((file.Mode & UnixFileMode.OtherExecute) != 0).IsEqualTo(file.Name == UiRelease.GetExecutable(runtime));
        }
    }

    /// <summary>Rejects an archive that changed after it was signed.</summary>
    /// <param name="runtime">The runtime identifier.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments(Windows)]
    [Arguments(Linux)]
    public async Task RejectsChangedArchiveAsync(string runtime)
    {
        await SignAsync();
        await ChangeAsync(Path.Combine(Signed, UiRelease.GetArchive(Version, runtime)));
        await Assert.That(() => UiProvenance.Verify(Unsigned, Signed, Version)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects contents that differ from the build, even with a new manifest for them.</summary>
    /// <param name="runtime">The runtime identifier.</param>
    /// <param name="name">The changed file.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments(Windows, "ReactiveDB/ReactiveDB.UI.exe")]
    [Arguments(Windows, SignedLibrary)]
    [Arguments(Windows, "ReactiveDB/notes.txt")]
    [Arguments(Linux, "ReactiveDB/notes.txt")]
    public async Task RejectsContentThatWasNotBuiltAsync(string runtime, string name)
    {
        await SignAsync();
        var path = Path.Combine(Signed, UiRelease.GetArchive(Version, runtime));
        var files = UiArchive.Read(path, runtime);
        var index = files.FindIndex(file => file.Name == name);
        var content = files[index].Content.AsSpan().ToArray();
        content[^1] ^= 1;
        content[2] ^= 1;
        files[index] = files[index] with { Content = content };
        File.Delete(path);
        UiArchive.Write(path, files, runtime);
        await File.WriteAllBytesAsync(Manifest, UiRelease.CreateManifest(Signed, Version));
        await Assert.That(() => UiProvenance.Verify(Unsigned, Signed, Version)).Throws<InvalidDataException>();
        await Assert.That(VerifyAsync).Throws<CryptographicException>();
    }

    /// <summary>Rejects an incomplete release and one with an additional file.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task RejectsWrongInventoryAsync()
    {
        await SignAsync();
        foreach (var path in Directory.GetFiles(Signed))
        {
            var content = await File.ReadAllBytesAsync(path);
            File.Delete(path);
            await Assert.That(() => UiProvenance.Verify(Unsigned, Signed, Version)).Throws<InvalidDataException>();
            await File.WriteAllBytesAsync(path, []);
            await Assert.That(() => UiProvenance.Verify(Unsigned, Signed, Version)).Throws<InvalidDataException>();
            await File.WriteAllBytesAsync(path, content);
        }

        _ = UiProvenance.Verify(Unsigned, Signed, Version);
        await File.WriteAllTextAsync(Path.Combine(Signed, "extra.txt"), "extra");
        await Assert.That(() => UiProvenance.Verify(Unsigned, Signed, Version)).Throws<InvalidDataException>();
    }

    /// <summary>Does not sign when an archive is missing.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task RefusesToSignIncompleteBuildAsync()
    {
        File.Delete(Path.Combine(Unsigned, UiRelease.GetArchive(Version, Linux)));
        await Assert.That(SignAsync).Throws<InvalidDataException>();
        await Assert.That(Directory.Exists(Signed)).IsFalse();
    }

    /// <summary>Rejects a changed manifest and a damaged signature.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task RejectsChangedManifestAsync()
    {
        await SignAsync();
        var signature = await File.ReadAllBytesAsync(Signature);
        await File.WriteAllBytesAsync(Signature, [.. signature, 0]);
        await Assert.That(VerifyAsync).Throws<CryptographicException>();
        await File.WriteAllBytesAsync(Signature, signature);
        await ChangeAsync(Manifest);
        await Assert.That(VerifyAsync).Throws<CryptographicException>();
        await Assert.That(async () => await UiOpenSsl.VerifyAsync(Manifest, Signature, Authority.Pin, await WriteRootsAsync())).Throws<InvalidOperationException>();
    }

    /// <summary>Rejects a valid signature of another certificate, also when its root is trusted.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task RejectsWrongCertificateAsync()
    {
        var manifest = "{}"u8.ToArray();
        var signature = await UiReleaseSigner.SignDetachedAsync(manifest, Other.CreateSession());
        X509Certificate2Collection roots = [Authority.Root, Other.Root];
        await Assert.That(UiManifestSignature.Verify(manifest, signature, Other.Pin, roots, roots)).Contains(Other.Pin);
        await Assert.That(() => UiManifestSignature.Verify(manifest, signature, Authority.Pin, roots, roots)).Throws<CryptographicException>();
        await Assert.That(() => UiManifestSignature.Verify(manifest, signature, Other.Pin, [Authority.Root], roots)).Throws<CryptographicException>();
        await Assert.That(() => UiManifestSignature.Verify(manifest, signature, Other.Pin, roots, [Authority.Root])).Throws<CryptographicException>();
    }

    /// <summary>Rejects signatures without a timestamp or without the certificates between the signer and the root.</summary>
    /// <param name="hasTimestamp">Whether there is a timestamp.</param>
    /// <param name="hasIssuer">Whether there is an issuer.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments(false, true)]
    [Arguments(true, false)]
    public async Task RejectsIncompleteSignatureAsync(bool hasTimestamp, bool hasIssuer)
    {
        var manifest = "{}"u8.ToArray();
        var signature = await UiReleaseSigner.SignDetachedAsync(manifest, Authority.CreateSession(hasTimestamp, hasIssuer));
        await Assert.That(() => UiManifestSignature.Verify(manifest, signature, Authority.Pin, [Authority.Root], [Authority.Root])).Throws<CryptographicException>();
    }

    /// <summary>Rejects names that leave the folder, symbols and missing programs.</summary>
    /// <param name="name">The additional entry, or an empty name to remove the program.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments("ReactiveDB/../evil.txt")]
    [Arguments("other/evil.txt")]
    [Arguments("ReactiveDB\\evil.txt")]
    [Arguments("ReactiveDB//evil.txt")]
    [Arguments("ReactiveDB/NOTES.txt")]
    [Arguments("ReactiveDB/ReactiveDB.UI.pdb")]
    [Arguments("")]
    public async Task RejectsUnsafeEntriesAsync(string name)
    {
        var path = Path.Combine(_work.FullName, "unsafe.zip");
        await using (var archive = await ZipFile.OpenAsync(path, ZipArchiveMode.Create))
        {
            string[] entries = name.Length == 0 ? ["ReactiveDB/notes.txt"] : ["ReactiveDB/notes.txt", name, "ReactiveDB/ReactiveDB.UI.exe"];
            foreach (var file in entries)
            {
                await using var target = await archive.CreateEntry(file).OpenAsync();
                await target.WriteAsync("MZ"u8.ToArray());
            }
        }

        await Assert.That(() => UiArchive.Read(path, Windows)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects links and programs that Unix would not run.</summary>
    /// <param name="type">The kind of the entry for the program.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments(TarEntryType.SymbolicLink)]
    [Arguments(TarEntryType.RegularFile)]
    public async Task RejectsUnusableProgramsAsync(TarEntryType type)
    {
        var path = Path.Combine(_work.FullName, "unsafe.tar.gz");
        await using (var output = File.Create(path))
        {
            await using var compressed = new GZipStream(output, CompressionLevel.Fastest);
            await using var writer = new TarWriter(compressed, TarEntryFormat.Pax);
            var entry = new PaxTarEntry(type, UiRelease.GetExecutable(Linux)) { Mode = UnixFileMode.UserRead };
            if (type is TarEntryType.SymbolicLink)
            {
                entry.LinkName = "/bin/sh";
            }
            else
            {
                entry.DataStream = new MemoryStream("program"u8.ToArray());
            }

            await writer.WriteEntryAsync(entry);
        }

        await Assert.That(() => UiArchive.Read(path, Linux)).Throws<InvalidDataException>();
    }

    /// <summary>Packs the layout of the packaging script for each kind of system.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task PacksLayoutAsync()
    {
        // One build serves the three parallel runs.
        _ = await ReleaseSignatures.RunAsync("dotnet", null, "build", GetPackageScript());
        await Task.WhenAll(
            PackAsync(Windows, "ReactiveDB.UI.exe", "ReactiveDB.UI.pdb", 1),
            PackAsync(Linux, "ReactiveDB.UI", "ReactiveDB.UI.dbg", 1),
            PackAsync(Mac, "ReactiveDB.UI", "ReactiveDB.UI.dSYM", BundleFiles));
    }

    /// <summary>Finds the packaging script.</summary>
    /// <param name="source">The path of this file.</param>
    /// <returns>The script.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static string GetPackageScript([CallerFilePath] string source = "") => Path.Combine(Path.GetDirectoryName(source)!, "PackageUi.cs");

    /// <summary>Creates the files of a small application.</summary>
    /// <param name="runtime">The runtime identifier.</param>
    /// <returns>The files.</returns>
    private static async Task<List<UiFile>> CreateFilesAsync(string runtime)
    {
        const UnixFileMode Data = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;
        const UnixFileMode Program = Data | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
        var time = new DateTimeOffset(2026, 1, 2, 3, 4, 6, TimeSpan.Zero);
        var isWindows = UiRelease.IsWindows(runtime);
        List<UiFile> files =
        [
            new(UiRelease.GetExecutable(runtime), Program, time, isWindows ? CreateImage() : "program"u8.ToArray()),
            new($"{UiRelease.GetFolder(runtime)}/notes.txt", Data, time, "notes"u8.ToArray()),
        ];
        if (isWindows)
        {
            files.Add(new("ReactiveDB/library.dll", Data, time, [.. CreateImage(), .. "!"u8]));
            files.Add(new(SignedLibrary, Data, time, await CreateSignedImageAsync()));
        }

        return files;
    }

    /// <summary>Creates a library with the signature of another publisher.</summary>
    /// <returns>The image.</returns>
    private static async Task<byte[]> CreateSignedImageAsync()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            await File.WriteAllBytesAsync(path, CreateImage());
            await new PeFileSigner().SignAsync(new(path, path, Other.CreateSession()), CancellationToken.None);
            return await File.ReadAllBytesAsync(path);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Creates a minimal library.</summary>
    /// <returns>The image.</returns>
    private static byte[] CreateImage()
    {
        var metadata = new MetadataBuilder();
        _ = metadata.AddModule(0, metadata.GetOrAddString("Test.dll"), metadata.GetOrAddGuid(Guid.NewGuid()), default, default);
        _ = metadata.AddAssembly(metadata.GetOrAddString("Test"), new(1, 0), default, default, default, System.Reflection.AssemblyHashAlgorithm.Sha1);
        var image = new BlobBuilder();
        _ = new ManagedPEBuilder(PEHeaderBuilder.CreateLibraryHeader(), new MetadataRootBuilder(metadata), new BlobBuilder()).Serialize(image);
        return image.ToArray();
    }

    /// <summary>Changes the last byte of a file.</summary>
    /// <param name="path">The file.</param>
    /// <returns>The asynchronous change.</returns>
    private static async Task ChangeAsync(string path)
    {
        var content = await File.ReadAllBytesAsync(path);
        content[^1] ^= 1;
        await File.WriteAllBytesAsync(path, content);
    }

    /// <summary>Signs the release with the test certificate.</summary>
    /// <returns>The asynchronous signature.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Task SignAsync() => UiReleaseSigner.SignAsync(Unsigned, Signed, Version, Authority.CreateSession(), TextWriter.Null);

    /// <summary>Lays out a published application and reads the result for an archive.</summary>
    /// <param name="runtime">The runtime identifier.</param>
    /// <param name="program">The published program.</param>
    /// <param name="symbols">The published symbols, which must not be packed.</param>
    /// <param name="count">The expected number of files.</param>
    /// <returns>The asynchronous check.</returns>
    private async Task PackAsync(string runtime, string program, string symbols, int count)
    {
        var published = Directory.CreateDirectory(Path.Combine(_work.FullName, runtime, "published"));
        await File.WriteAllTextAsync(Path.Combine(published.FullName, program), "MZ");
        await File.WriteAllTextAsync(Path.Combine(published.FullName, symbols), "symbols");
        var layout = Path.Combine(_work.FullName, runtime, "layout");
        string[] arguments = [runtime, layout, Version, "--published", published.FullName];
        _ = await ReleaseSignatures.RunAsync("dotnet", null, ["run", "--no-build", "--file", GetPackageScript(), "--", .. arguments]);
        var files = UiArchive.ReadFolder(Path.Combine(layout, UiRelease.GetFolder(runtime)), runtime);
        await Assert.That(files.Exists(file => file.Name == UiRelease.GetExecutable(runtime))).IsTrue();
        await Assert.That(files.Count).IsEqualTo(count);
    }

    /// <summary>Verifies the manifest signature with the test root.</summary>
    /// <returns>The evidence.</returns>
    private async Task<string> VerifyAsync() =>
        UiManifestSignature.Verify(await File.ReadAllBytesAsync(Manifest), await File.ReadAllBytesAsync(Signature), Authority.Pin, [Authority.Root], [Authority.Root]);

    /// <summary>Writes the test root like the root lists of the SDK.</summary>
    /// <returns>The files.</returns>
    private async Task<UiTrust> WriteRootsAsync()
    {
        var path = Path.Combine(_work.FullName, "root.pem");
        await File.WriteAllTextAsync(path, Authority.Root.ExportCertificatePem());
        return new(path, path);
    }
}
