// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using ReactiveDB.UI.Platform;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Features.Sources;
using ReactiveDB.UI.Tests.Views;

namespace ReactiveDB.UI.Tests;

/// <summary>Exercises file association against temporary directories and in-memory operating system services.</summary>
public sealed partial class FileAssociationTests
{
    /// <summary>Relative desktop installation path.</summary>
    private const string DesktopFile = "applications/reactivedb-ui.desktop";

    /// <summary>Maximum time for the isolated listener.</summary>
    private const int TimeoutSeconds = TestHangGuard.Seconds;

    /// <summary>An ordinary Linux executable.</summary>
    private const string Executable = "/opt/reactivedb/ReactiveDB.UI";

    /// <summary>A Windows executable whose path needs quotes.</summary>
    private const string WindowsExecutable = @"C:\Program Files\ReactiveDB\ReactiveDB.UI.exe";

    /// <summary>A bundled macOS executable.</summary>
    private const string MacExecutable = "/Applications/ReactiveDB.app/Contents/MacOS/ReactiveDB.UI";

    /// <summary>The default application entry written for databases.</summary>
    private const string DefaultEntry = "application/x-reactivedb=reactivedb-ui.desktop;";

    /// <summary>The number of files installed in the data directory.</summary>
    private const int InstalledFiles = 4;

    /// <summary>The Windows extension key.</summary>
    private const string ExtensionKey = $@"{WindowsAssociation.Classes}\{WindowsAssociation.Extension}";

    /// <summary>The database icon file and resource name.</summary>
    private const string IconName = "reactivedb-file.ico";

    /// <summary>Another application's programmatic identifier.</summary>
    private const string OtherProgram = "Other.Program";

    /// <summary>A Launch Services failure.</summary>
    private const int LaunchServicesError = -10_814;

    /// <summary>Installs and removes a Linux association while its document reaches one running-profile request.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task LinuxIsolatedAssociationRoundTrip()
    {
        using var directory = new TemporaryDirectory();
        var association = CreateLinux(directory, new());
        await Assert.That((await association.RegisterAsync(CancellationToken.None)).State).IsEqualTo(AssociationState.Registered);
        await Assert.That(await File.ReadAllTextAsync(directory.Data(DesktopFile)))
            .Contains($"Exec={Executable} %F");

        await AssertOneOpenRequestAsync(directory);

        await Assert.That((await association.UnregisterAsync(CancellationToken.None)).State).IsEqualTo(AssociationState.Removed);
        await Assert.That(File.Exists(directory.Data(DesktopFile))).IsFalse();
        await Assert.That(File.Exists(directory.Data("mime/packages/reactivedb.xml"))).IsFalse();
        await Assert.That(ReadDefaults(directory)).DoesNotContain(DefaultEntry);
    }

    /// <summary>Exercises Windows registration and removal without accessing the user's registry.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task WindowsIsolatedAssociationRoundTrip()
    {
        using var directory = new TemporaryDirectory();
        var shell = new MemoryShell();
        var association = new WindowsAssociation(shell, WindowsExecutable, directory.Root);
        await Assert.That((await association.RegisterAsync(CancellationToken.None)).State).IsEqualTo(AssociationState.Registered);
        var command = shell.Read($@"{WindowsAssociation.Classes}\{WindowsAssociation.ProgramId}\shell\open\command", string.Empty);
        await Assert.That(command).IsEqualTo($"\"{WindowsExecutable}\" \"%1\"");

        await AssertOneOpenRequestAsync(directory, command);

        await Assert.That((await association.UnregisterAsync(CancellationToken.None)).State).IsEqualTo(AssociationState.Removed);
        await Assert.That(shell.Describe()).IsEmpty();
        await Assert.That(File.Exists(Path.Combine(directory.Root, IconName))).IsFalse();
    }

    /// <summary>Checks the macOS registration and explicit bundle-managed removal contract in an isolated service.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task MacIsolatedAssociationRoundTrip()
    {
        using var directory = new TemporaryDirectory();
        var services = new MemoryLaunchServices();
        var association = new MacAssociation(services, MacExecutable);
        await Assert.That((await association.RegisterAsync(CancellationToken.None)).State).IsEqualTo(AssociationState.Registered);
        await Assert.That(services.Bundle).IsEqualTo("/Applications/ReactiveDB.app");

        await AssertOneOpenRequestAsync(directory);

        var removal = await association.UnregisterAsync(CancellationToken.None);
        await Assert.That(removal.State).IsEqualTo(AssociationState.Unsupported);
        await Assert.That(removal.Message).Contains("delete ReactiveDB.app");
    }

    /// <summary>Installs every file, refreshes both caches and writes the default.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task LinuxInstallsFreshAssociation()
    {
        using var directory = new TemporaryDirectory();
        var tools = new RecordingTools();
        var result = await CreateLinux(directory, tools).RegisterAsync(CancellationToken.None);

        await Assert.That(result.State).IsEqualTo(AssociationState.Registered);
        await Assert.That(ReadDefaults(directory)).IsEqualTo($"[Default Applications]\n{DefaultEntry}\n");
        await Assert.That(await File.ReadAllBytesAsync(directory.Data("mime/packages/reactivedb.xml"))).IsEquivalentTo(AssociationAssets.Read("reactivedb.xml"));
        await Assert.That(await File.ReadAllBytesAsync(directory.Data("icons/hicolor/scalable/mimetypes/application-x-reactivedb.svg")))
            .IsEquivalentTo(AssociationAssets.Read("reactivedb-file.svg"));
        await Assert.That(await File.ReadAllBytesAsync(directory.Data("icons/hicolor/scalable/apps/reactivedb-ui.svg"))).IsEquivalentTo(AssociationAssets.Read("reactivedb.svg"));

        var entry = await File.ReadAllTextAsync(directory.Data(DesktopFile));
        await Assert.That(entry).Contains($"\nExec={Executable} %F\n");
        await Assert.That(entry).Contains("\nMimeType=application/x-reactivedb;\n");
        await Assert.That(tools.Calls).IsEquivalentTo(
            [$"update-mime-database {directory.Data("mime")}", $"update-desktop-database {directory.Data("applications")}"]);
    }

    /// <summary>Leaves a current association untouched and runs no tools.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task LinuxIsIdempotent()
    {
        using var directory = new TemporaryDirectory();
        _ = await CreateLinux(directory, new()).RegisterAsync(CancellationToken.None);
        var before = Snapshot(directory);
        var tools = new RecordingTools();

        var result = await CreateLinux(directory, tools).RegisterAsync(CancellationToken.None);

        await Assert.That(result.State).IsEqualTo(AssociationState.AlreadyRegistered);
        await Assert.That(tools.Calls).IsEmpty();
        await Assert.That(Snapshot(directory)).IsEquivalentTo(before);
    }

    /// <summary>Updates the entry when the executable moves.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task LinuxFollowsMovedExecutable()
    {
        using var directory = new TemporaryDirectory();
        _ = await CreateLinux(directory, new()).RegisterAsync(CancellationToken.None);
        var tools = new RecordingTools();

        var result = await CreateLinux(directory, tools, "/usr/bin/reactivedb").RegisterAsync(CancellationToken.None);

        await Assert.That(result.State).IsEqualTo(AssociationState.Registered);
        await Assert.That(await File.ReadAllTextAsync(directory.Data(DesktopFile))).Contains("\nExec=/usr/bin/reactivedb %F\n");
        await Assert.That(tools.Calls).IsEquivalentTo([$"update-desktop-database {directory.Data("applications")}"]);
    }

    /// <summary>Still sets the default when a cache tool fails, and says so.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task LinuxReportsFailedCacheTools()
    {
        using var directory = new TemporaryDirectory();
        var result = await CreateLinux(directory, new(succeeds: false)).RegisterAsync(CancellationToken.None);

        await Assert.That(result.State).IsEqualTo(AssociationState.Registered);
        await Assert.That(result.Message).Contains("could not be refreshed");
        await Assert.That(ReadDefaults(directory)).Contains(DefaultEntry);
    }

    /// <summary>Preserves every unrelated byte of an existing default application list.</summary>
    /// <param name="before">The existing content.</param>
    /// <param name="after">The expected content.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(
        "# caf\u00e9\n[Added Associations]\napplication/x-reactivedb=other.desktop;\n\n[Default Applications]\ntext/plain=vim.desktop\n",
        "# caf\u00e9\n[Added Associations]\napplication/x-reactivedb=other.desktop;\n\n[Default Applications]\napplication/x-reactivedb=reactivedb-ui.desktop;\ntext/plain=vim.desktop\n")]
    [Arguments(
        "[Default Applications]\napplication/x-reactivedb=other.desktop\ntext/plain=vim.desktop",
        "[Default Applications]\napplication/x-reactivedb=reactivedb-ui.desktop;other.desktop;\ntext/plain=vim.desktop")]
    [Arguments(
        "[Default Applications]\r\napplication/x-reactivedb=other.desktop;reactivedb-ui.desktop;\r\n",
        "[Default Applications]\r\napplication/x-reactivedb=reactivedb-ui.desktop;other.desktop;\r\n")]
    [Arguments("[Added Associations]\na/b=c.desktop", "[Added Associations]\na/b=c.desktop\n\n[Default Applications]\napplication/x-reactivedb=reactivedb-ui.desktop;\n")]
    [Arguments("[Default Applications]\r\n", "[Default Applications]\r\napplication/x-reactivedb=reactivedb-ui.desktop;\r\n")]
    [Arguments("[Default Applications]\napplication/x-reactivedb = reactivedb-ui.desktop\n", "[Default Applications]\napplication/x-reactivedb = reactivedb-ui.desktop\n")]
    public async Task LinuxPreservesDefaults(string before, string after)
    {
        using var directory = new TemporaryDirectory();
        await directory.WriteDefaultsAsync(before);

        _ = await CreateLinux(directory, new()).RegisterAsync(CancellationToken.None);

        await Assert.That(ReadDefaults(directory)).IsEqualTo(after);
    }

    /// <summary>Preserves bytes that are not valid UTF-8.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task LinuxPreservesUnknownEncoding()
    {
        using var directory = new TemporaryDirectory();
        byte[] original = [.. "# "u8, 0xFF, 0xE9, .. "\n"u8];
        _ = Directory.CreateDirectory(directory.Config);
        await File.WriteAllBytesAsync(directory.Defaults, original);

        _ = await CreateLinux(directory, new()).RegisterAsync(CancellationToken.None);

        var content = await File.ReadAllBytesAsync(directory.Defaults);
        await Assert.That(content[..original.Length]).IsEquivalentTo(original);
    }

    /// <summary>Writes through a symbolic link and keeps the target's permissions.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task LinuxKeepsLinkedDefaults()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var directory = new TemporaryDirectory();
        const UnixFileMode Mode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        var target = Path.Combine(directory.Root, "dotfiles.list");
        await File.WriteAllTextAsync(target, "[Default Applications]\n");
        File.SetUnixFileMode(target, Mode);
        _ = Directory.CreateDirectory(directory.Config);
        _ = File.CreateSymbolicLink(directory.Defaults, target);

        _ = await CreateLinux(directory, new()).RegisterAsync(CancellationToken.None);

        await Assert.That(new FileInfo(directory.Defaults).LinkTarget).IsEqualTo(target);
        await Assert.That(await File.ReadAllTextAsync(target)).Contains(DefaultEntry);
        await Assert.That(File.GetUnixFileMode(target)).IsEqualTo(Mode);
    }

    /// <summary>Quotes and escapes special characters as the desktop entry specification requires.</summary>
    /// <param name="executable">The literal path.</param>
    /// <param name="expected">The Exec value.</param>
    /// <param name="tryExpected">The TryExec value.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("/opt/My Apps/ui", "\"/opt/My Apps/ui\" %F", "/opt/My Apps/ui")]
    [Arguments("/opt/50%/ui", "/opt/50%%/ui %F", "/opt/50%/ui")]
    [Arguments("/opt/a\"b/ui", @"""/opt/a\\""b/ui"" %F", "/opt/a\"b/ui")]
    [Arguments("/opt/a$b`c/ui", @"""/opt/a\\$b\\`c/ui"" %F", "/opt/a$b`c/ui")]
    [Arguments(@"/opt/a\b/ui", @"""/opt/a\\\\b/ui"" %F", @"/opt/a\\b/ui")]
    [Arguments("/opt/a\nb/ui", @"""/opt/a\nb/ui"" %F", @"/opt/a\nb/ui")]
    public async Task DesktopEntryEscapesPaths(string executable, string expected, string tryExpected)
    {
        var entry = DesktopEntry.Create(executable);
        await Assert.That(entry).Contains($"\nExec={expected}\n");
        await Assert.That(entry).Contains($"\nTryExec={tryExpected}\n");
    }

    /// <summary>Removes only installed files and entries.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task LinuxUnregistersOnlyItsOwnChanges()
    {
        const string Original = "[Default Applications]\ntext/plain=vim.desktop\n\n[Added Associations]\na/b=c.desktop;\n";
        using var directory = new TemporaryDirectory();
        await directory.WriteDefaultsAsync(Original);
        string[] unrelated = ["applications/other.desktop", "mime/packages/other.xml", "icons/hicolor/scalable/apps/other.svg"];
        foreach (var name in unrelated)
        {
            _ = Directory.CreateDirectory(Path.GetDirectoryName(directory.Data(name))!);
            await File.WriteAllTextAsync(directory.Data(name), name);
        }

        _ = await CreateLinux(directory, new()).RegisterAsync(CancellationToken.None);
        await Assert.That(Directory.GetFiles(directory.Data(string.Empty), "*react*", SearchOption.AllDirectories).Length).IsEqualTo(InstalledFiles);

        // Removal does not need to know which executable is running.
        var result = await CreateLinux(directory, new(), executable: null).UnregisterAsync(CancellationToken.None);

        await Assert.That(result.State).IsEqualTo(AssociationState.Removed);
        await Assert.That(ReadDefaults(directory)).IsEqualTo(Original);
        await Assert.That(Directory.GetFiles(directory.Data(string.Empty), "*react*", SearchOption.AllDirectories)).IsEmpty();
        foreach (var name in unrelated)
        {
            await Assert.That(await File.ReadAllTextAsync(directory.Data(name))).IsEqualTo(name);
        }
    }

    /// <summary>Restores the previous default and creates nothing when no association exists.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task LinuxUnregisterRestoresFallback()
    {
        using var directory = new TemporaryDirectory();
        var association = CreateLinux(directory, new());
        await Assert.That((await association.UnregisterAsync(CancellationToken.None)).State).IsEqualTo(AssociationState.Removed);
        await Assert.That(Directory.GetFileSystemEntries(directory.Root)).IsEmpty();

        await directory.WriteDefaultsAsync("[Default Applications]\napplication/x-reactivedb=other.desktop;\n");
        _ = await association.RegisterAsync(CancellationToken.None);
        _ = await association.UnregisterAsync(CancellationToken.None);
        await Assert.That(ReadDefaults(directory)).IsEqualTo("[Default Applications]\napplication/x-reactivedb=other.desktop;\n");
    }

    /// <summary>Refuses executables that a desktop entry cannot start.</summary>
    /// <param name="executable">The executable.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(null)]
    [Arguments("/opt/a=b/ui")]
    public async Task LinuxRejectsUnusableExecutables(string? executable)
    {
        using var directory = new TemporaryDirectory();
        var result = await CreateLinux(directory, new(), executable).RegisterAsync(CancellationToken.None);
        await Assert.That(result.State).IsEqualTo(AssociationState.Unsupported);
        await Assert.That(Directory.GetFileSystemEntries(directory.Root)).IsEmpty();
    }

    /// <summary>Uses absolute XDG overrides and ignores relative ones.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task LinuxResolvesBaseDirectories()
    {
        var home = Path.GetTempPath();
        var data = Path.Combine(home, "data");
        var locations = LinuxLocations.Resolve(name => name == "XDG_DATA_HOME" ? data : "relative", home);
        await Assert.That(locations).IsEqualTo(new(data, Path.Combine(home, ".config")));
        await Assert.That(static () => LinuxLocations.Resolve(static _ => null, string.Empty)).Throws<InvalidOperationException>();
    }

    /// <summary>Distinguishes missing, successful and failed desktop tools.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task LinuxToolsReportFailure()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var tools = new LinuxDesktopTools("relative:/bin:/usr/bin");
        await Assert.That(await tools.RefreshAsync("reactivedb-missing-tool", "/", CancellationToken.None)).IsTrue();
        await Assert.That(await tools.RefreshAsync("true", "/", CancellationToken.None)).IsTrue();
        await Assert.That(await tools.RefreshAsync("false", "/", CancellationToken.None)).IsFalse();
        using var cancelled = new CancellationTokenSource(TimeSpan.FromMilliseconds(InstalledFiles));
        await Assert.That(async () => await tools.RefreshAsync("sleep", "30", cancelled.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Selects the AppImage only for a process inside its mount, and rejects the shared host.</summary>
    /// <param name="process">The process path.</param>
    /// <param name="image">The APPIMAGE value.</param>
    /// <param name="mount">The APPDIR value.</param>
    /// <param name="expected">The selected path.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("/tmp/.mount_x/usr/bin/ReactiveDB.UI", "/home/me/ReactiveDB.AppImage", "/tmp/.mount_x", "/home/me/ReactiveDB.AppImage")]
    [Arguments(Executable, "/home/me/Editor.AppImage", "/tmp/.mount_x", Executable)]
    [Arguments(Executable, null, null, Executable)]
    [Arguments("/usr/share/dotnet/dotnet", null, null, null)]
    [Arguments(null, null, null, null)]
    public async Task LocatesExecutable(string? process, string? image, string? mount, string? expected) =>
        await Assert.That(ExecutableLocator.Find(process, name => name == "APPIMAGE" ? image : mount)).IsEqualTo(expected);

    /// <summary>Writes the complete Windows registration once.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task WindowsRegistersOnce()
    {
        using var directory = new TemporaryDirectory();
        var shell = new MemoryShell();
        var association = new WindowsAssociation(shell, WindowsExecutable, directory.Root);

        var result = await association.RegisterAsync(CancellationToken.None);

        await Assert.That(result.State).IsEqualTo(AssociationState.Registered);
        await Assert.That(shell.Read(ExtensionKey, string.Empty)).IsEqualTo(WindowsAssociation.ProgramId);
        await Assert.That(shell.Read(@"Software\Classes\.dbrx\OpenWithProgids", WindowsAssociation.ProgramId)).IsEqualTo(string.Empty);
        await Assert.That(shell.Read(@"Software\Classes\ReactiveDB.Database\shell\open\command", string.Empty)).IsEqualTo($"\"{WindowsExecutable}\" \"%1\"");
        await Assert.That(shell.Read(@"Software\Classes\ReactiveDB.Database\DefaultIcon", string.Empty))
            .IsEqualTo($"\"{Path.Combine(directory.Root, IconName)}\",0");
        await Assert.That(shell.Read(@"Software\RegisteredApplications", "ReactiveDB")).IsEqualTo(@"Software\ReactiveDB\Capabilities");
        await Assert.That(await File.ReadAllBytesAsync(Path.Combine(directory.Root, IconName))).IsEquivalentTo(AssociationAssets.Read(IconName));
        await Assert.That(shell.Notifications).IsEqualTo(1);

        await Assert.That((await association.RegisterAsync(CancellationToken.None)).State).IsEqualTo(AssociationState.AlreadyRegistered);
        await Assert.That(shell.Notifications).IsEqualTo(1);
    }

    /// <summary>Reports, but never changes, a protected user selection.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task WindowsRespectsUserChoice()
    {
        using var directory = new TemporaryDirectory();
        var shell = new MemoryShell();
        shell.Write(WindowsAssociation.UserChoice, "ProgId", OtherProgram);

        var result = await new WindowsAssociation(shell, WindowsExecutable, directory.Root).RegisterAsync(CancellationToken.None);

        await Assert.That(result.Message).Contains("Settings");
        await Assert.That(shell.Read(WindowsAssociation.UserChoice, "ProgId")).IsEqualTo(OtherProgram);
    }

    /// <summary>Removes the Windows registration without touching other applications.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task WindowsUnregistersOnlyItsOwnValues()
    {
        using var directory = new TemporaryDirectory();
        var shell = new MemoryShell();
        shell.Write(@"Software\RegisteredApplications", "Other", "kept");
        var before = shell.Describe();
        var association = new WindowsAssociation(shell, WindowsExecutable, directory.Root);
        _ = await association.RegisterAsync(CancellationToken.None);
        _ = await association.UnregisterAsync(CancellationToken.None);
        await Assert.That(shell.Describe()).IsEquivalentTo(before);
        await Assert.That(Directory.GetFiles(directory.Root)).IsEmpty();

        _ = await association.RegisterAsync(CancellationToken.None);
        shell.Write(ExtensionKey, string.Empty, OtherProgram);
        _ = await association.UnregisterAsync(CancellationToken.None);
        await Assert.That(shell.Read(ExtensionKey, string.Empty)).IsEqualTo(OtherProgram);
    }

    /// <summary>Removes the entry that Explorer copies after it opens a database, and keeps the entry of another application.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task WindowsRemovesTheEntryOfExplorer()
    {
        const string explorer = @"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\.dbrx\OpenWithProgids";
        using var directory = new TemporaryDirectory();
        var shell = new MemoryShell();
        shell.Write(explorer, OtherProgram, string.Empty);
        var association = new WindowsAssociation(shell, WindowsExecutable, directory.Root);
        _ = await association.RegisterAsync(CancellationToken.None);
        shell.Write(explorer, WindowsAssociation.ProgramId, string.Empty);

        _ = await association.UnregisterAsync(CancellationToken.None);

        await Assert.That(shell.ReadNames(explorer)).IsEquivalentTo([OtherProgram]);
    }

    /// <summary>Finds only the main executable of an application bundle.</summary>
    /// <param name="executable">The executable.</param>
    /// <param name="expected">The bundle.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(MacExecutable, "/Applications/ReactiveDB.app")]
    [Arguments("/Applications/ReactiveDB.app/Contents/MacOS/tools/helper", null)]
    [Arguments("/Applications/ReactiveDB/Contents/MacOS/ReactiveDB.UI", null)]
    [Arguments("/usr/local/bin/ReactiveDB.UI", null)]
    public async Task MacFindsBundle(string executable, string? expected) =>
        await Assert.That(MacBundle.Find(executable)).IsEqualTo(expected);

    /// <summary>Registers a bundle once and removes nothing.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task MacRegistersOnce()
    {
        var services = new MemoryLaunchServices();
        var association = new MacAssociation(services, MacExecutable);
        await Assert.That((await association.RegisterAsync(CancellationToken.None)).State).IsEqualTo(AssociationState.Registered);
        await Assert.That(services.Bundle).IsEqualTo("/Applications/ReactiveDB.app");
        await Assert.That((await association.RegisterAsync(CancellationToken.None)).State).IsEqualTo(AssociationState.AlreadyRegistered);
        await Assert.That((await association.UnregisterAsync(CancellationToken.None)).State).IsEqualTo(AssociationState.Unsupported);
    }

    /// <summary>Explains why a macOS process cannot own the association.</summary>
    /// <param name="executable">The executable.</param>
    /// <param name="hint">The advice in the message.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(null, "dotnet")]
    [Arguments("/usr/local/bin/ReactiveDB.UI", "scripts/PackageUi.cs")]
    [Arguments("/private/var/folders/x/AppTranslocation/y/d/ReactiveDB.app/Contents/MacOS/ReactiveDB.UI", "Applications folder")]
    public async Task MacExplainsUnsupportedLocations(string? executable, string hint)
    {
        var services = new MemoryLaunchServices();
        var result = await new MacAssociation(services, executable).RegisterAsync(CancellationToken.None);
        await Assert.That(result.State).IsEqualTo(AssociationState.Unsupported);
        await Assert.That(result.Message).Contains(hint);
        await Assert.That(services.Bundle).IsNull();
    }

    /// <summary>Reports a Launch Services error.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task MacReportsFailure()
    {
        var result = await new MacAssociation(new MemoryLaunchServices(LaunchServicesError), MacExecutable).RegisterAsync(CancellationToken.None);
        await Assert.That(result.State).IsEqualTo(AssociationState.Failed);
        await Assert.That(result.Message).Contains("-10814");
    }

    /// <summary>Converts exceptions and cancellation to failed results.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task NeverThrows()
    {
        var failed = await FileAssociation.ExecuteAsync(static _ => throw new IOException("disk full"), CancellationToken.None);
        await Assert.That(failed.State).IsEqualTo(AssociationState.Failed);
        await Assert.That(failed.Message).Contains("disk full");

        // A cancelled token returns before any platform code runs.
        await Assert.That((await FileAssociation.RegisterAsync(new(canceled: true))).State).IsEqualTo(AssociationState.Failed);
        await Assert.That((await FileAssociation.UnregisterAsync(new(canceled: true))).State).IsEqualTo(AssociationState.Failed);
    }

    /// <summary>Sends a portable filename with spaces and literal quotes to a unique running profile exactly once.</summary>
    /// <param name="directory">The isolated profile directory.</param>
    /// <param name="command">Windows command template from simulated registration.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertOneOpenRequestAsync(TemporaryDirectory directory, string? command = null)
    {
        var path = Path.Combine(directory.Root, "Café 'stock' database.dbrx");
        var arguments = new[] { path };
        if (OperatingSystem.IsWindows() && command is not null)
        {
            const int executableAndDocument = 2;
            var argv = NativeMethods.SplitWindowsCommand(command.Replace("%1", path, StringComparison.Ordinal), out var count);
            try
            {
                await Assert.That(argv).IsNotEqualTo(nint.Zero);
                await Assert.That(count).IsEqualTo(executableAndDocument);
                await Assert.That(Marshal.PtrToStringUni(Marshal.ReadIntPtr(argv))).IsEqualTo(WindowsExecutable);
                arguments[0] = Marshal.PtrToStringUni(Marshal.ReadIntPtr(argv, nint.Size))!;
                await Assert.That(arguments[0]).IsEqualTo(path);
            }
            finally
            {
                _ = NativeMethods.FreeWindowsArguments(argv);
            }
        }

        await File.WriteAllTextAsync(path, string.Empty);
        var instance = new RunningInstance(Path.Combine(directory.Root, "settings.json"));
        var requests = new List<string[]>();
        using var closing = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        var listening = instance.ListenAsync(requests.Add, closing.Token);
        try
        {
            while (!await instance.TryHandOverAsync([]))
            {
                closing.Token.ThrowIfCancellationRequested();
                await Task.Yield();
            }

            await Assert.That(await instance.TryHandOverAsync(arguments)).IsTrue();
        }
        finally
        {
            await closing.CancelAsync();
            await listening;
        }

        await Assert.That(requests.Count).IsEqualTo(1);
        await Assert.That(requests[0]).IsEquivalentTo([path]);
        if (command is null)
        {
            return;
        }

        File.Delete(path);
        await DatabaseSamples.CreateAsync(path, 1);
        await Interface.RunAsync(async view =>
        {
            await view.Shell.Sources.OpenPathsAsync(requests[0]);
            await Assert.That(view.Shell.Sources.Items.Count).IsEqualTo(1);
            var source = view.Shell.Sources.Items[0];
            await Assert.That(source.Location).IsEqualTo(path);
            await Assert.That(await SessionReader.TextAsync(source, "SELECT id FROM items")).IsEqualTo("1");
        });
    }

    /// <summary>Creates the Linux implementation over temporary directories.</summary>
    /// <param name="directory">The directories.</param>
    /// <param name="tools">The recorded tools.</param>
    /// <param name="executable">The executable.</param>
    /// <returns>The implementation.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static LinuxAssociation CreateLinux(TemporaryDirectory directory, RecordingTools tools, string? executable = Executable) =>
        new(new(directory.Data(string.Empty), directory.Config), tools, executable);

    /// <summary>Reads the default application list.</summary>
    /// <param name="directory">The directories.</param>
    /// <returns>The content.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static string ReadDefaults(TemporaryDirectory directory) => File.ReadAllText(directory.Defaults);

    /// <summary>Lists every file with its last write time.</summary>
    /// <param name="directory">The directories.</param>
    /// <returns>The files.</returns>
    private static List<string> Snapshot(TemporaryDirectory directory)
    {
        var files = new List<string>();
        foreach (var path in Directory.EnumerateFiles(directory.Root, "*", SearchOption.AllDirectories))
        {
            files.Add($"{path} {File.GetLastWriteTimeUtc(path).Ticks}");
        }

        return files;
    }

    /// <summary>Windows command-line parsing used by the association fixture.</summary>
    private static partial class NativeMethods
    {
        /// <summary>Parses the expanded Windows association command.</summary>
        /// <param name="command">Full command line.</param>
        /// <param name="count">Number of arguments including the executable.</param>
        /// <returns>Windows-allocated argument vector.</returns>
        [LibraryImport("shell32.dll", EntryPoint = "CommandLineToArgvW", StringMarshalling = StringMarshalling.Utf16)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial nint SplitWindowsCommand(string command, out int count);

        /// <summary>Frees the buffer returned by the Windows command-line parser.</summary>
        /// <param name="arguments">Argument vector.</param>
        /// <returns>Zero on success.</returns>
        [LibraryImport("kernel32.dll", EntryPoint = "LocalFree")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial nint FreeWindowsArguments(nint arguments);
    }

    /// <summary>Owns temporary XDG directories.</summary>
    private sealed class TemporaryDirectory : IDisposable
    {
        /// <summary>Gets the root directory.</summary>
        internal string Root { get; } = Directory.CreateTempSubdirectory("reactivedb-association-").FullName;

        /// <summary>Gets the configuration directory.</summary>
        internal string Config => Path.Combine(Root, "config");

        /// <summary>Gets the default application list.</summary>
        internal string Defaults => Path.Combine(Config, "mimeapps.list");

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Dispose() => Directory.Delete(Root, recursive: true);

        /// <summary>Resolves a path in the data directory.</summary>
        /// <param name="path">A relative path with forward slashes.</param>
        /// <returns>The absolute path.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal string Data(string path) => Path.Join(Root, "data", path.Replace('/', Path.DirectorySeparatorChar));

        /// <summary>Creates the default application list.</summary>
        /// <param name="content">The content.</param>
        /// <returns>Write completion.</returns>
        internal Task WriteDefaultsAsync(string content)
        {
            _ = Directory.CreateDirectory(Config);
            return File.WriteAllTextAsync(Defaults, content);
        }
    }

    /// <summary>Records cache refreshes and creates the caches the real tools would.</summary>
    /// <param name="succeeds">Whether each tool succeeds.</param>
    private sealed class RecordingTools(bool succeeds = true) : ILinuxDesktopTools
    {
        /// <summary>Gets the commands in order.</summary>
        internal List<string> Calls { get; } = [];

        /// <inheritdoc/>
        public async Task<bool> RefreshAsync(string tool, string directory, CancellationToken cancellationToken)
        {
            Calls.Add($"{tool} {directory}");
            var cache = tool == "update-mime-database" ? "mime.cache" : "mimeinfo.cache";
            await File.WriteAllTextAsync(Path.Combine(directory, cache), tool, cancellationToken);
            return succeeds;
        }
    }

    /// <summary>Stores the default handler in memory.</summary>
    /// <param name="status">The status every change returns.</param>
    private sealed class MemoryLaunchServices(int status = 0) : IMacLaunchServices
    {
        /// <summary>The default handler.</summary>
        private (string ContentType, string Bundle) _handler;

        /// <summary>Gets the registered bundle.</summary>
        internal string? Bundle { get; private set; }

        /// <inheritdoc/>
        public bool IsDefaultHandler(string contentType, string bundleIdentifier) => _handler == (contentType, bundleIdentifier);

        /// <inheritdoc/>
        public int RegisterBundle(string bundle)
        {
            Bundle = bundle;
            return status;
        }

        /// <inheritdoc/>
        public int SetDefaultHandler(string contentType, string bundleIdentifier)
        {
            _handler = (contentType, bundleIdentifier);
            return status;
        }
    }
}
