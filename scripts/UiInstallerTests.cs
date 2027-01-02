// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using TUnit.Core.Enums;

namespace ReactiveDB.Verification;

/// <summary>Builds, signs and verifies small Windows installers with test certificates. Nothing is installed. WiX and the reader of the tables need Windows.</summary>
[DebuggerDisplay("{_work}")]
[RunOn(OS.Windows)]
[SupportedOSPlatform("windows")]
public sealed class UiInstallerTests
{
    /// <summary>The version of the test release.</summary>
    private const string Version = "1.2.3-rc.4";

    /// <summary>The tested package.</summary>
    private const string Windows = "win-x64";

    /// <summary>The certificates of the release.</summary>
    private static readonly UiTestAuthority Authority = new();

    /// <summary>The certificates of another publisher.</summary>
    private static readonly UiTestAuthority Other = new();

    /// <summary>The archives, the unsigned installers and the installers with other content, which all tests share.</summary>
    private static DirectoryInfo? _shared;

    /// <summary>The working directory of one test.</summary>
    private DirectoryInfo _work = null!;

    /// <summary>Gets the directory with the archives.</summary>
    private static string Archives => Path.Combine(_shared!.FullName, "archives");

    /// <summary>Gets the directory with the unsigned installers.</summary>
    private static string Unsigned => Path.Combine(_shared!.FullName, "unsigned");

    /// <summary>Gets the directory with installers that do not have the content of the archives.</summary>
    private static string Different => Path.Combine(_shared!.FullName, "different");

    /// <summary>Gets the directory with the signed installers.</summary>
    private string Signed => Path.Combine(_work.FullName, "signed");

    /// <summary>Gets a signed installer.</summary>
    private string Installer => Path.Combine(Signed, UiInstaller.GetName(Version, Windows));

    /// <summary>Builds the installers once.</summary>
    /// <returns>The asynchronous setup.</returns>
    [Before(Class)]
    public static async Task BuildAsync()
    {
        _shared = Directory.CreateTempSubdirectory("reactivedb-ui-installers-");
        _ = Directory.CreateDirectory(Archives);
        var builds = new List<Task>();
        foreach (var runtime in UiInstaller.Runtimes)
        {
            var files = CreateFiles(runtime);
            UiArchive.Write(Path.Combine(Archives, UiRelease.GetArchive(Version, runtime)), files, runtime);
            builds.Add(UiInstallerBuilder.BuildAsync(files, Version, runtime, Unsigned));

            // Only one byte of the x64 package differs, and the other package has one more file.
            var changed = new List<UiFile>(files);
            if (runtime == Windows)
            {
                changed[1] = changed[1] with { Content = "Library"u8.ToArray() };
            }
            else
            {
                changed.Add(changed[0] with { Name = "ReactiveDB/extra.txt" });
            }

            builds.Add(UiInstallerBuilder.BuildAsync(changed, Version, runtime, Different));
        }

        await Task.WhenAll(builds);
    }

    /// <summary>Deletes the installers. Other systems than Windows skip all tests and have built none.</summary>
    /// <returns>The asynchronous cleanup.</returns>
    [After(Class)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task DeleteSharedAsync() => _shared is null ? Task.CompletedTask : DirectoryCleanup.DeleteAsync(_shared);

    /// <summary>Signs the installers.</summary>
    /// <returns>The asynchronous setup.</returns>
    [Before(Test)]
    public async Task SignAsync()
    {
        _work = Directory.CreateTempSubdirectory("reactivedb-ui-installer-test-");
        await UiInstallerSigner.SignAsync(Unsigned, Signed, Version, Authority.CreateSession(), TextWriter.Null);
    }

    /// <summary>Deletes the files of the test.</summary>
    /// <returns>The asynchronous cleanup.</returns>
    [After(Test)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task DeleteAsync() => DirectoryCleanup.DeleteAsync(_work);

    /// <summary>Accepts installers that have exactly the files of the archives.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task AcceptsCompleteInstallersAsync()
    {
        var installed = await UiInstallerProvenance.VerifyAsync(Archives, Unsigned, Signed, Version);
        await Assert.That(installed.Count).IsEqualTo(CreateFiles(Windows).Count * UiInstaller.Runtimes.Length);
        foreach (var runtime in UiInstaller.Runtimes)
        {
            await Assert.That(VerifySignature(await File.ReadAllBytesAsync(Path.Combine(Signed, UiInstaller.GetName(Version, runtime))), Authority)).Contains("CN=Test Clock");
        }
    }

    /// <summary>The application works for an uninstallation while the registry still names its folder and files, never for the old package of an upgrade, and at the end of an installation.</summary>
    /// <param name="runtime">The package.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments("win-x64")]
    [Arguments("win-arm64")]
    public async Task RunsApplicationAtTheRightTimeAsync(string runtime)
    {
        const int columns = 3;
        var order = new Dictionary<string, int>(StringComparer.Ordinal);
        var conditions = new Dictionary<string, string>(StringComparer.Ordinal);
        using var database = new UiInstallerDatabase(Path.Combine(Unsigned, UiInstaller.GetName(Version, runtime)));
        foreach (var row in database.Read("SELECT `Action`, `Sequence`, `Condition` FROM `InstallExecuteSequence`", columns))
        {
            order.Add(row[0], int.Parse(row[1], CultureInfo.InvariantCulture));
            conditions.Add(row[0], row[^1]);
        }

        // Windows Installer changes nothing before InstallInitialize and accepts no such action earlier.
        const string removal = "BeforeRemoval";
        const string installation = "AfterInstallation";
        await Assert.That(order[removal]).IsGreaterThan(order["InstallInitialize"]);
        await Assert.That(order[removal]).IsLessThan(order["RemoveRegistryValues"]);
        await Assert.That(order[removal]).IsLessThan(order["RemoveFiles"]);
        await Assert.That(order[installation]).IsGreaterThan(order["WriteRegistryValues"]);
        await Assert.That(order[installation]).IsGreaterThan(order["InstallFiles"]);
        await Assert.That(order[installation]).IsLessThan(order["InstallFinalize"]);

        // Windows sets UPGRADINGPRODUCTCODE only for the old package of an upgrade.
        await Assert.That(conditions[removal]).IsEqualTo("REMOVE=\"ALL\" AND NOT UPGRADINGPRODUCTCODE");
        await Assert.That(conditions[installation]).IsEqualTo("NOT REMOVE=\"ALL\"");

        // The installer asks for the cleanup, so that it is not forgotten when the application cannot start.
        var pending = database.Read($"SELECT `Value` FROM `Registry` WHERE `Key`='{UiInstaller.EntryKey}' AND `Name`='{UiInstaller.CleanupPending}'", 1);
        await Assert.That(pending.Count).IsEqualTo(1);
        await Assert.That(pending[0][0]).IsEqualTo("1");
    }

    /// <summary>Rejects a missing, an empty and an additional installer.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task RejectsWrongInventoryAsync()
    {
        var content = await File.ReadAllBytesAsync(Installer);
        File.Delete(Installer);
        await Assert.That(VerifyAsync).Throws<InvalidDataException>();
        await File.WriteAllBytesAsync(Installer, []);
        await Assert.That(VerifyAsync).Throws<InvalidDataException>();
        await File.WriteAllBytesAsync(Installer, content);
        await VerifyAsync();
        await File.WriteAllTextAsync(Path.Combine(Signed, "extra.msi"), "extra");
        await Assert.That(VerifyAsync).Throws<InvalidDataException>();
    }

    /// <summary>Does not sign when an installer is missing.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task RefusesToSignIncompleteBuildAsync()
    {
        var input = _work.CreateSubdirectory("incomplete").FullName;
        File.Copy(Path.Combine(Unsigned, UiInstaller.GetName(Version, Windows)), Path.Combine(input, UiInstaller.GetName(Version, Windows)));
        var output = Path.Combine(_work.FullName, "output");
        await Assert.That(() => UiInstallerSigner.SignAsync(input, output, Version, Authority.CreateSession(), TextWriter.Null)).Throws<InvalidDataException>();
        await Assert.That(Directory.Exists(output)).IsFalse();
    }

    /// <summary>Rejects an installer without a signature.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task RejectsUnsignedInstallerAsync()
    {
        File.Copy(Path.Combine(Unsigned, UiInstaller.GetName(Version, Windows)), Installer, overwrite: true);
        await Assert.That(VerifyAsync).Throws<InvalidDataException>();
        await Assert.That(async () => VerifySignature(await File.ReadAllBytesAsync(Installer), Authority)).Throws<CryptographicException>();
    }

    /// <summary>Rejects an installer that changed after it was signed.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task RejectsChangedInstallerAsync()
    {
        var content = await File.ReadAllBytesAsync(Installer);
        var index = content.AsSpan().IndexOf("ReactiveDB can only be installed"u8);
        await Assert.That(index).IsGreaterThan(0);
        content[index] ^= 1;
        await File.WriteAllBytesAsync(Installer, content);
        await Assert.That(VerifyAsync).Throws<InvalidDataException>();
        await Assert.That(() => VerifySignature(content, Authority)).Throws<CryptographicException>();
    }

    /// <summary>Rejects a valid signature of another publisher, also when its root is trusted.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task RejectsWrongPublisherAsync()
    {
        var output = Path.Combine(_work.FullName, "foreign");
        await UiInstallerSigner.SignAsync(Unsigned, output, Version, Other.CreateSession(), TextWriter.Null);
        var content = await File.ReadAllBytesAsync(Path.Combine(output, UiInstaller.GetName(Version, Windows)));
        await Assert.That(VerifySignature(content, Other)).Contains(Other.Pin);
        await Assert.That(() => UiInstallerSignature.Verify(content, Authority.Pin, [Authority.Root, Other.Root], [Authority.Root, Other.Root])).Throws<CryptographicException>();
        await Assert.That(() => UiInstallerSignature.Verify(content, Other.Pin, [Authority.Root], [Other.Root])).Throws<CryptographicException>();
    }

    /// <summary>Rejects a signature without a timestamp.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task RejectsMissingTimestampAsync()
    {
        var output = Path.Combine(_work.FullName, "timeless");
        await UiInstallerSigner.SignAsync(Unsigned, output, Version, Authority.CreateSession(hasTimestamp: false), TextWriter.Null);
        await Assert.That(async () => VerifySignature(await File.ReadAllBytesAsync(Path.Combine(output, UiInstaller.GetName(Version, Windows))), Authority)).Throws<CryptographicException>();
    }

    /// <summary>Rejects installers with another file or other content than the archives, although their signatures are valid.</summary>
    /// <param name="runtime">The package that differs. The other one is as it should be.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments("win-x64")]
    [Arguments("win-arm64")]
    public async Task RejectsOtherContentAsync(string runtime)
    {
        var input = _work.CreateSubdirectory("input").FullName;
        foreach (var each in UiInstaller.Runtimes)
        {
            var name = UiInstaller.GetName(Version, each);
            File.Copy(Path.Combine(each == runtime ? Different : Unsigned, name), Path.Combine(input, name));
        }

        var output = Path.Combine(_work.FullName, "output");
        await UiInstallerSigner.SignAsync(input, output, Version, Authority.CreateSession(), TextWriter.Null);
        await Assert.That(VerifySignature(await File.ReadAllBytesAsync(Path.Combine(output, UiInstaller.GetName(Version, runtime))), Authority)).Contains(Authority.Pin);
        var error = await Assert.That(() => UiInstallerProvenance.VerifyAsync(Archives, input, output, Version)).Throws<InvalidDataException>();
        await Assert.That(error!.Message).Contains(runtime);
    }

    /// <summary>Creates the files of a small application with a folder in a folder.</summary>
    /// <param name="runtime">The runtime identifier.</param>
    /// <returns>The files.</returns>
    private static List<UiFile> CreateFiles(string runtime)
    {
        const UnixFileMode mode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        var time = new DateTimeOffset(2026, 1, 2, 3, 4, 6, TimeSpan.Zero);
        return
        [
            new(UiRelease.GetExecutable(runtime), mode, time, Encoding.UTF8.GetBytes($"MZ {runtime}")),
            new("ReactiveDB/library.dll", mode, time, "library"u8.ToArray()),
            new("ReactiveDB/data/more/Notes & facts.txt", mode, time, "notes"u8.ToArray()),
            new("ReactiveDB/data/empty.txt", mode, time, []),
            new("ReactiveDB/LICENSE", mode, time, Encoding.UTF8.GetBytes(TestUiRelease.LicenseFixture)),
            new("ReactiveDB/THIRD-PARTY-NOTICES.txt", mode, time, Encoding.UTF8.GetBytes(TestUiRelease.NoticeFixture)),
        ];
    }

    /// <summary>Verifies a signature with the roots of one publisher.</summary>
    /// <param name="content">The installer.</param>
    /// <param name="authority">The publisher.</param>
    /// <returns>The evidence.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static string VerifySignature(byte[] content, UiTestAuthority authority) => UiInstallerSignature.Verify(content, authority.Pin, [authority.Root], [authority.Root]);

    /// <summary>Verifies the signed installers.</summary>
    /// <returns>The asynchronous check.</returns>
    private async Task VerifyAsync() => _ = await UiInstallerProvenance.VerifyAsync(Archives, Unsigned, Signed, Version);
}
