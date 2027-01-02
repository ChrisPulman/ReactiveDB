// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using ReactiveDB.UI.Updates;

namespace ReactiveDB.Verification;

/// <summary>Tests the decisions of the Apple signing job with fake values. The Apple tools themselves exist only on macOS.</summary>
[DebuggerDisplay("{_work}")]
public sealed class UiMacTests
{
    /// <summary>The version of the test release.</summary>
    private const string Version = "1.2.3-rc.4";

    /// <summary>The tested package.</summary>
    private const string Mac = "osx-arm64";

    /// <summary>A fake Apple team.</summary>
    private const string Team = "AB12CD34EF";

    /// <summary>The fingerprint of a fake certificate.</summary>
    private const string Fingerprint = "0123456789ABCDEF0123456789ABCDEF01234567";

    /// <summary>What <c>codesign</c> writes for a signature without an identity.</summary>
    private const string AdHocReport = """
        Executable=/work/ReactiveDB.app/Contents/MacOS/ReactiveDB.UI
        Identifier=io.github.chrispulman.reactivedb
        Format=app bundle with Mach-O thin (arm64)
        CodeDirectory v=20400 size=512 flags=0x2(adhoc) hashes=10+3 location=embedded
        Signature=adhoc
        Info.plist entries=16
        TeamIdentifier=not set
        """;

    /// <summary>What <c>codesign</c> writes for a complete Developer ID signature.</summary>
    private const string DeveloperReport = $"""
        Executable=/work/ReactiveDB.app/Contents/MacOS/ReactiveDB.UI
        Identifier=io.github.chrispulman.reactivedb
        Format=app bundle with Mach-O thin (arm64)
        CodeDirectory v=20500 size=512 flags=0x10000(runtime) hashes=10+3 location=embedded
        Signature size=9012
        Authority=Developer ID Application: Test Owner ({Team})
        Authority=Developer ID Certification Authority
        Authority=Apple Root CA
        Timestamp=2 Jan 2026 at 03:04:05
        TeamIdentifier={Team}
        """;

    /// <summary>The working directory of one test.</summary>
    private DirectoryInfo _work = null!;

    /// <summary>Creates the working directory.</summary>
    [Before(Test)]
    public void Create() => _work = Directory.CreateTempSubdirectory("reactivedb-ui-mac-test-");

    /// <summary>Deletes the working directory.</summary>
    /// <returns>The asynchronous cleanup.</returns>
    [After(Test)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task DeleteAsync() => DirectoryCleanup.DeleteAsync(_work);

    /// <summary>Checks every combination of present and missing secrets.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task NeedsAllSecretsOrNoneAsync()
    {
        var names = UiMacSwitch.Secrets;
        var all = (1 << names.Length) - 1;
        for (var present = 0; present <= all; present++)
        {
            var mask = present;
            string Select() => UiMacSwitch.Select(name => (mask & (1 << Array.IndexOf(names, name))) != 0 ? "true" : "false");
            if (present == 0 || present == all)
            {
                await Assert.That(Select()).IsEqualTo(present == 0 ? UiMacSwitch.AdHoc : UiMacSwitch.DeveloperId);
                continue;
            }

            var message = (await Assert.That(Select).Throws<InvalidOperationException>())!.Message;
            for (var index = 0; index < names.Length; index++)
            {
                await Assert.That(message.Contains(names[index], StringComparison.Ordinal)).IsEqualTo((mask & (1 << index)) == 0);
            }
        }
    }

    /// <summary>Stops when the workflow passes nothing or the secret itself, and does not repeat the text.</summary>
    /// <param name="value">The wrong text.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("fake-secret")]
    public async Task RejectsUnknownSwitchAsync(string? value)
    {
        var error = await Assert.That(() => UiMacSwitch.Select(_ => value)).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).DoesNotContain("fake-secret");
    }

    /// <summary>Accepts exactly one certificate for distribution outside the App Store.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task FindsOnlyDeveloperIdAsync()
    {
        const string Identity = $"  1) {Fingerprint} \"Developer ID Application: Test (Owner) Ltd ({Team})\"\n";
        await Assert.That(UiMacReport.FindIdentity($"{Identity}     1 valid identities found\n")).IsEqualTo((Fingerprint, Team));
        foreach (var report in (string[])["     0 valid identities found\n", Identity.Replace("Developer ID Application", "Apple Development", StringComparison.Ordinal), $"{Identity}{Identity}"])
        {
            await Assert.That(() => UiMacReport.FindIdentity(report)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Distinguishes both kinds of signatures.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task RequiresExpectedSignatureAsync()
    {
        UiMacReport.RequireSignature(AdHocReport, null);
        UiMacReport.RequireSignature(DeveloperReport, Team);
        await Assert.That(static () => UiMacReport.RequireSignature(AdHocReport, Team)).Throws<InvalidDataException>();
        await Assert.That(static () => UiMacReport.RequireSignature(DeveloperReport, null)).Throws<InvalidDataException>();
        await Assert.That(static () => UiMacReport.RequireSignature(DeveloperReport, "ZZ12CD34EF")).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a Developer ID signature that Apple would not notarise.</summary>
    /// <param name="present">The text of a complete signature.</param>
    /// <param name="replacement">The text of the incomplete one.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments("0x10000(runtime)", "0x0(none)")]
    [Arguments("Timestamp=", "Signed Time=")]
    [Arguments("Developer ID Application", "Apple Development")]
    [Arguments("TeamIdentifier=AB12CD34EF", "TeamIdentifier=not set")]
    [Arguments("Apple Root CA", "Other Root CA")]
    public async Task RejectsIncompleteSignatureAsync(string present, string replacement)
    {
        var report = DeveloperReport.Replace(present, replacement, StringComparison.Ordinal);
        await Assert.That(report).IsNotEqualTo(DeveloperReport);
        await Assert.That(() => UiMacReport.RequireSignature(report, Team)).Throws<InvalidDataException>();
    }

    /// <summary>Accepts only the status and the source of a notarised application.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task RequiresNotarisationAsync()
    {
        await Assert.That(UiMacReport.ReadSubmission("""{"id":"1-2","status":"Accepted"}""")).IsEqualTo(("1-2", true));
        await Assert.That(UiMacReport.ReadSubmission("""{"id":"1-2","status":"Invalid"}""")).IsEqualTo(("1-2", false));
        await Assert.That(UiMacReport.ReadSubmission("""{"id":"1-2"}""")).IsEqualTo(("1-2", false));
        await Assert.That(static () => UiMacReport.ReadSubmission("{}")).Throws<InvalidDataException>();
        UiMacReport.RequireNotarised("ReactiveDB.app: accepted\nsource=Notarized Developer ID\n");
        foreach (var report in (string[])["ReactiveDB.app: accepted\nsource=Developer ID\n", "ReactiveDB.app: rejected\nsource=Unnotarized Developer ID\n", string.Empty])
        {
            await Assert.That(() => UiMacReport.RequireNotarised(report)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Keeps the ticket and the signature from the signed bundle to the staged update.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task KeepsTicketInUpdateAsync()
    {
        var archive = Pack("signed", CreateFiles(isSigned: true));
        var bundle = await UiMacBundle.ExtractAsync(archive, Mac, Path.Combine(_work.FullName, "layout"));
        var again = Directory.CreateDirectory(Path.Combine(_work.FullName, "again")).FullName;
        var final = Path.Combine(again, UiRelease.GetArchive(Version, Mac));
        UiArchive.Write(final, UiArchive.ReadFolder(bundle, Mac), Mac);

        var staged = Directory.CreateDirectory(Path.Combine(_work.FullName, "staged")).FullName;
        UpdateArchive.Extract(final, staged, Mac);
        foreach (var file in CreateFiles(isSigned: true))
        {
            await Assert.That((await File.ReadAllBytesAsync(Path.Combine(staged, file.Name))).AsSpan().SequenceEqual(file.Content)).IsTrue();
        }

        await Assert.That(Directory.GetFiles(staged, "*", SearchOption.AllDirectories).Length).IsEqualTo(CreateFiles(isSigned: true).Count);
        await Assert.That(string.Join(' ', UiMacBundle.FindCode(bundle).ConvertAll(Path.GetFileName))).IsEqualTo("library.dylib ReactiveDB.UI");
    }

    /// <summary>Accepts only the changes that signing explains.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task ComparesWithBuildAsync()
    {
        var built = Pack("built", CreateFiles(isSigned: false));
        var signed = Pack("signed", CreateFiles(isSigned: true));
        UiMacBundle.Compare(built, built, Mac, UiMacSwitch.AdHoc);
        UiMacBundle.Compare(built, signed, Mac, UiMacSwitch.DeveloperId);
        await Assert.That(() => UiMacBundle.Compare(built, signed, Mac, UiMacSwitch.AdHoc)).Throws<InvalidDataException>();
        await Assert.That(() => UiMacBundle.Compare(built, built, Mac, UiMacSwitch.DeveloperId)).Throws<InvalidDataException>();

        var files = CreateFiles(isSigned: true);
        var plain = files.FindIndex(static file => file.Name.EndsWith(".plist", StringComparison.Ordinal));
        List<UiFile>[] wrong =
        [
            [.. files, files[plain] with { Name = "ReactiveDB.app/Contents/extra.txt" }],
            [.. files[..plain], .. files[(plain + 1)..]],
            [.. files[..plain], files[plain] with { Content = "other"u8.ToArray() }, .. files[(plain + 1)..]],
            [files[0] with { Content = "script"u8.ToArray() }, .. files[1..]],
        ];
        for (var index = 0; index < wrong.Length; index++)
        {
            var archive = Pack($"wrong{index}", wrong[index]);
            await Assert.That(() => UiMacBundle.Compare(built, archive, Mac, UiMacSwitch.DeveloperId)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Creates the files of a small bundle.</summary>
    /// <param name="isSigned">Whether Apple signing changed the code and added a ticket.</param>
    /// <returns>The files.</returns>
    private static List<UiFile> CreateFiles(bool isSigned)
    {
        const UnixFileMode Data = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;
        const UnixFileMode Program = Data | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
        var time = new DateTimeOffset(2026, 1, 2, 3, 4, 6, TimeSpan.Zero);
        var kind = isSigned ? (byte)1 : (byte)0;
        List<UiFile> files =
        [
            new(UiRelease.GetExecutable(Mac), Program, time, [0xCF, 0xFA, 0xED, 0xFE, kind]),
            new("ReactiveDB.app/Contents/MacOS/library.dylib", Data, time, [0xCA, 0xFE, 0xBA, 0xBE, kind]),
            new("ReactiveDB.app/Contents/Info.plist", Data, time, "description"u8.ToArray()),
            new("ReactiveDB.app/Contents/_CodeSignature/CodeResources", Data, time, [kind]),
            new("ReactiveDB.app/Contents/Resources/LICENSE", Data, time, Encoding.UTF8.GetBytes(TestUiRelease.LicenseFixture)),
            new("ReactiveDB.app/Contents/Resources/THIRD-PARTY-NOTICES.txt", Data, time, Encoding.UTF8.GetBytes(TestUiRelease.NoticeFixture)),
        ];
        if (isSigned)
        {
            files.Add(new(UiMacBundle.Ticket, Data, time, "ticket"u8.ToArray()));
        }

        return files;
    }

    /// <summary>Writes an archive into a new directory.</summary>
    /// <param name="name">The directory.</param>
    /// <param name="files">The files.</param>
    /// <returns>The archive.</returns>
    private string Pack(string name, List<UiFile> files)
    {
        var archive = Path.Combine(Directory.CreateDirectory(Path.Combine(_work.FullName, name)).FullName, UiRelease.GetArchive(Version, Mac));
        UiArchive.Write(archive, files, Mac);
        return archive;
    }
}
