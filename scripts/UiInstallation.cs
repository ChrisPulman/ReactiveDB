// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace ReactiveDB.Verification;

/// <summary>The installed application of the current user. It changes the computer, so only <c>InstallUi.cs</c> uses it, in GitHub Actions.</summary>
/// <param name="Older">The older installer.</param>
/// <param name="Installer">The tested installer.</param>
[SupportedOSPlatform("windows")]
internal sealed record UiInstallation(string Older, string Installer)
{
    /// <summary>The program.</summary>
    internal const string Program = "ReactiveDB.UI.exe";

    /// <summary>The inventory of the updater.</summary>
    internal const string Inventory = ".reactivedb-files";

    /// <summary>The time between two looks at the application.</summary>
    internal static readonly TimeSpan Step = TimeSpan.FromMilliseconds(500);

    /// <summary>The name of the application, its folders and its shortcut.</summary>
    private const string Name = "ReactiveDB";

    /// <summary>The command that opens a database. Only the application registers it.</summary>
    private const string Command = @"Software\Classes\ReactiveDB.Database\shell\open\command";

    /// <summary>Windows needs more time on a busy runner.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(2);

    /// <summary>The keys of the current user that must not exist without the application.</summary>
    private static readonly string[] Keys =
    [
        UiInstaller.EntryKey,
        UiInstaller.FilesKey,
        @"Software\ReactiveDB",
        @"Software\Classes\.dbrx",
        @"Software\Classes\ReactiveDB.Database",
    ];

    /// <summary>Gets the installation folder.</summary>
    internal static string Folder { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", Name);

    /// <summary>Gets the settings of the user.</summary>
    internal static string Settings { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Name, "settings.json");

    /// <summary>Gets the folder for the data that the application can create again.</summary>
    private static string Data { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Name);

    /// <summary>Gets the shortcut in the start menu.</summary>
    private static string Shortcut { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "ReactiveDB.lnk");

    /// <summary>Runs Windows Installer without a window and requires its result.</summary>
    /// <param name="phase">The change being checked.</param>
    /// <param name="action">The action, such as <c>/i</c>.</param>
    /// <param name="installer">The installer.</param>
    /// <param name="expected">The expected exit code. Zero also means that Windows does not have to restart.</param>
    /// <returns>A task that completes after the change.</returns>
    /// <exception cref="InvalidOperationException">The result is different.</exception>
    internal static async Task RunAsync(string phase, string action, string installer, int expected = 0)
    {
        const int shown = 200;
        await WaitForOthersAsync();
        var log = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            await PhaseAsync(phase, async token =>
            {
                using var process = Process.Start("msiexec.exe", [action, installer, "/qn", "/norestart", "/l*v!", log]);
                int status;
                try
                {
                    status = (await process.WaitForExitStatusAsync(token)).ExitCode;
                    token.ThrowIfCancellationRequested();
                }
                finally
                {
                    await StopAsync(process);
                }

                var text = await File.ReadAllLinesAsync(log, token);
                if (status != expected)
                {
                    foreach (var line in text.AsSpan(Math.Max(0, text.Length - shown)).ToArray())
                    {
                        await Console.Out.WriteLineAsync(line.AsMemory(), token);
                    }

                    throw new InvalidOperationException($"msiexec {action} {Path.GetFileName(installer)} ended with {status} instead of {expected}.");
                }

                // The installer ignores errors of the application, so that a removal always succeeds. The check must not ignore them.
                if (Array.Find(text, static line => line.Contains("returned actual error code", StringComparison.Ordinal)) is { } problem)
                {
                    throw new InvalidOperationException($"The application failed during the installation: {problem}");
                }
            });
        }
        finally
        {
            File.Delete(log);
        }
    }

    /// <summary>Starts the application and checks that it closes normally during an upgrade or on request.</summary>
    /// <param name="upgrade">The installer to run while the application is open, if any.</param>
    /// <returns>A task that completes after the application exits.</returns>
    internal static async Task CheckApplicationAsync(string? upgrade = null)
    {
        var path = Path.Combine(Folder, Program);
        using var process = new Process { StartInfo = new(path) { UseShellExecute = false } };
        var started = false;
        try
        {
            await PhaseAsync("Start the application and wait for its window and registration", async token =>
            {
                started = process.Start();
                Require(started, $"Cannot start '{path}'.");
                using var timer = new PeriodicTimer(Step);
                while (process.MainWindowHandle == 0 || Read(Command, string.Empty) != $"\"{path}\" \"%1\"")
                {
                    Require(!process.HasExited, "The application exited before opening its window and registering itself.");
                    _ = await timer.WaitForNextTickAsync(token);
                    process.Refresh();
                }
            });

            if (upgrade is not null)
            {
                await RunAsync("Upgrade the running application", "/i", upgrade);
            }

            var phase = upgrade is null ? "Close the application" : "Wait for the upgraded application to exit";
            await PhaseAsync(phase, async token =>
            {
                if (upgrade is null)
                {
                    Require(process.CloseMainWindow(), "The window of the application cannot be closed.");
                }

                var status = await process.WaitForExitStatusAsync(token);
                token.ThrowIfCancellationRequested();
                Require(status is { ExitCode: 0, Signal: null, Canceled: false }, $"The application was not closed in the normal way. It ended with {status}.");
            });
        }
        finally
        {
            // An unsuccessful upgrade can leave the application running.
            if (started)
            {
                await StopAsync(process);
            }
        }
    }

    /// <summary>Records the start of a check and gives it a fresh deadline.</summary>
    /// <param name="phase">The operation about to run.</param>
    /// <param name="check">The work to complete before the deadline.</param>
    /// <returns>A task that completes with the check.</returns>
    /// <exception cref="TimeoutException">The phase exceeded its deadline.</exception>
    internal static async Task PhaseAsync(string phase, Func<CancellationToken, Task> check)
    {
        await LogAsync(phase);
        using var deadline = new CancellationTokenSource(Limit);
        try
        {
            await check(deadline.Token);
            deadline.Token.ThrowIfCancellationRequested();
        }
        catch (OperationCanceledException error) when (deadline.IsCancellationRequested)
        {
            throw new TimeoutException($"{phase} timed out after {Limit}.", error);
        }
    }

    /// <summary>Reports a phase or evidence with a UTC timestamp.</summary>
    /// <param name="message">The phase or evidence.</param>
    /// <returns>Completion of the write.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Task LogAsync(string message) => Console.Out.WriteLineAsync($"[{TimeProvider.System.GetUtcNow():O}] {message}.");

    /// <summary>Leaves what an update of the application itself leaves: changed files, new files, an inventory and an unfinished transaction.</summary>
    /// <param name="token">The phase deadline.</param>
    /// <returns>A task that completes after all files are written.</returns>
    internal static async Task SimulateUpdateAsync(CancellationToken token)
    {
        // Each line has the digest before and after a change. A file of the inventory has no change, and a new file has no digest before.
        var before = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in Directory.GetFiles(Folder, "*", SearchOption.AllDirectories))
        {
            before.Add(Path.GetRelativePath(Folder, path), await HashAsync(path, token));
        }

        foreach (var (name, content) in ((string, byte[])[])[("e_sqlite3.dll", "updated"u8.ToArray()), ("added.dll", "added"u8.ToArray()), (Path.Combine("data", "added.txt"), "nested"u8.ToArray())])
        {
            var path = Path.Combine(Folder, name);
            _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllBytesAsync(path, content, token);
        }

        // Like the updater, it lists every file of the release with the separators of Windows, also the files that the package has too.
        var inventory = new StringBuilder();
        var journal = new StringBuilder();
        foreach (var path in Directory.GetFiles(Folder, "*", SearchOption.AllDirectories))
        {
            var name = Path.GetRelativePath(Folder, path);
            var digest = await HashAsync(path, token);
            _ = inventory.AppendLine($"{digest}\t-\t{name}");
            if (name != Program)
            {
                _ = journal.AppendLine($"{before.GetValueOrDefault(name, "-")}\t{digest}\t{name}");
            }
        }

        // The inventory changes before the program, which is always the last file.
        var list = Path.Combine(Folder, Inventory);
        await File.WriteAllTextAsync(list, inventory.ToString(), token);
        _ = journal.AppendLine($"-\t{await HashAsync(list, token)}\t{Inventory}").AppendLine($"{before[Program]}\t{before[Program]}\t{Program}");
        var transaction = $"{Folder}.reactivedb-update";
        _ = Directory.CreateDirectory(transaction);
        await File.WriteAllTextAsync($"{transaction}.owner", Folder, token);
        await File.WriteAllTextAsync(Path.Combine(transaction, "journal"), journal.ToString(), token);

        // The updater keeps its downloads here.
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.Combine(Folder, Program).ToUpperInvariant())));
        var download = Directory.CreateDirectory(Path.Combine(Data, "Updates", key, "download")).FullName;
        await File.WriteAllTextAsync(Path.Combine(download, Program), "download", token);
    }

    /// <summary>Requires exactly the files and the registration of a package.</summary>
    /// <param name="version">The version that Windows shows.</param>
    /// <param name="files">The files by their path below the folder.</param>
    /// <param name="token">The phase deadline.</param>
    /// <returns>A task that completes after the check.</returns>
    /// <exception cref="InvalidOperationException">The installation is different.</exception>
    internal static async Task RequireInstalledAsync(string version, Dictionary<string, byte[]> files, CancellationToken token)
    {
        var installed = Directory.GetFiles(Folder, "*", SearchOption.AllDirectories);
        foreach (var path in installed)
        {
            var name = Path.GetRelativePath(Folder, path).Replace('\\', '/');
            Require(files.TryGetValue(name, out var content) && (await File.ReadAllBytesAsync(path, token)).AsSpan().SequenceEqual(content), $"'{name}' is not a file of the package.");
        }

        Require(installed.Length == files.Count, $"{installed.Length} of {files.Count} files are installed.");
        RequireNoTransaction();
        using var names = Registry.CurrentUser.OpenSubKey(UiInstaller.FilesKey);
        var listed = Array.FindAll(names?.GetValueNames() ?? [], static name => !name.EndsWith('/'));
        Require(new HashSet<string>(listed, StringComparer.Ordinal).SetEquals(files.Keys), "The list of the installed files is wrong.");
        Require(File.Exists(Shortcut), "The start menu has no entry.");
        RequireEntry("DisplayName", Name);
        RequireEntry("DisplayVersion", version);
        RequireEntry("InstallLocation", $@"{Folder}\");
        RequireEntry("DisplayIcon", Path.Combine(Folder, Program));
        RequireEntry("HelpLink", "https://github.com/ChrisPulman/ReactiveDB/issues");
        Require(Read(UiInstaller.EntryKey, UiInstaller.CleanupPending) is null, "The application has not finished the installation.");
        Require(CountEntries() == 1, "The list of installed applications does not have exactly one entry.");
    }

    /// <summary>Requires that nothing of the application is left except the files of the user.</summary>
    /// <param name="kept">The files of the user in the installation folder.</param>
    /// <exception cref="InvalidOperationException">Something is left, or a file of the user is gone.</exception>
    internal static void RequireRemoved(params string[] kept)
    {
        var left = Directory.Exists(Folder) ? Directory.GetFileSystemEntries(Folder, "*", SearchOption.AllDirectories) : [];
        var expected = new HashSet<string>(Array.ConvertAll(kept, static name => Path.Combine(Folder, name)), StringComparer.OrdinalIgnoreCase);
        Require(expected.SetEquals(left), $"The installation folder has: {string.Join(", ", left)}.");
        Require(kept.Length != 0 || !Directory.Exists(Folder), "The empty installation folder is left.");
        RequireNoTransaction();
        Require(!Directory.Exists(Data), $"'{Data}' is left.");
        Require(!File.Exists(Shortcut), "The entry of the start menu is left.");
        foreach (var name in Keys)
        {
            using var key = Registry.CurrentUser.OpenSubKey(name);
            Require(key is null, $"The registry key '{name}' is left.");
        }

        Require(Read(@"Software\RegisteredApplications", Name) is null, "The application is still in the list of default applications.");
        Require(CountEntries() == 0, "The application is still in the list of installed applications.");
    }

    /// <summary>Requires a condition.</summary>
    /// <param name="condition">The condition.</param>
    /// <param name="problem">What is wrong otherwise.</param>
    /// <exception cref="InvalidOperationException">The condition is not met.</exception>
    internal static void Require(bool condition, string problem)
    {
        if (!condition)
        {
            throw new InvalidOperationException(problem);
        }
    }

    /// <summary>Ends only the process started by the check and bounds the wait for termination.</summary>
    /// <param name="process">The process to end.</param>
    /// <returns>A task that completes after termination.</returns>
    internal static async Task StopAsync(Process process)
    {
        const int cleanupSeconds = 10;
        if (process.HasExited)
        {
            return;
        }

        process.Kill();
        using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(cleanupSeconds));
        await process.WaitForExitAsync(cleanup.Token);
    }

    /// <summary>
    /// Waits until only the application uses the installed files. Windows Installer closes every program that uses them. On a hosted runner, the agent of GitHub
    /// sometimes reads a program for some seconds after its start, and GitHub takes the computer away when that agent ends.
    /// </summary>
    /// <returns>A task that completes when no other program uses the files.</returns>
    private static async Task WaitForOthersAsync()
    {
        // The agent opens the file twice, so one look could be between both.
        const int looks = 2;
        if (!Directory.Exists(Folder))
        {
            return;
        }

        await PhaseAsync("Wait until no other program uses the installed files", static async token =>
        {
            var reported = string.Empty;
            for (var free = 0; free < looks;)
            {
                var own = UiWindowsAssociationProbe.ProcessIds();
                var users = UiFileUsers.Read(Directory.GetFiles(Folder, "*", SearchOption.AllDirectories));
                var others = string.Join(", ", Array.FindAll(users, user => !own.Contains(user.Id)));
                free = others.Length == 0 ? free + 1 : 0;
                if (others.Length != 0 && others != reported)
                {
                    await LogAsync($"The installed files are also in use by {others}");
                    reported = others;
                }

                if (free < looks)
                {
                    await Task.Delay(Step, token);
                }
            }
        });
    }

    /// <summary>Hashes a file like the updater.</summary>
    /// <param name="path">The file.</param>
    /// <param name="token">The phase deadline.</param>
    /// <returns>The digest.</returns>
    private static async Task<string> HashAsync(string path, CancellationToken token) => Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(path, token)));

    /// <summary>Requires a value in the list of installed applications.</summary>
    /// <param name="name">The value.</param>
    /// <param name="expected">The text.</param>
    private static void RequireEntry(string name, string expected)
    {
        var actual = Read(UiInstaller.EntryKey, name);
        Require(actual == expected, $"{name} is '{actual}' instead of '{expected}'.");
    }

    /// <summary>Requires that no transaction of the updater is left beside the installation.</summary>
    private static void RequireNoTransaction()
    {
        // On Windows, the pattern "ReactiveDB.*" would also find the installation folder itself.
        var parent = Path.GetDirectoryName(Folder)!;
        var left = Directory.Exists(parent) ? Directory.GetFileSystemEntries(parent, $"{Name}.reactivedb-update*") : [];
        Require(left.Length == 0, $"A transaction of the updater is left: {string.Join(", ", left)}.");
    }

    /// <summary>Counts what Windows shows as ReactiveDB in the list of installed applications.</summary>
    /// <returns>The number of visible entries.</returns>
    private static int CountEntries()
    {
        const string list = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
        var count = 0;
        foreach (var hive in (RegistryKey[])[Registry.CurrentUser, Registry.LocalMachine])
        {
            using var entries = hive.OpenSubKey(list);
            foreach (var name in entries?.GetSubKeyNames() ?? [])
            {
                using var entry = entries!.OpenSubKey(name);
                if (entry?.GetValue("DisplayName") is Name && entry.GetValue("SystemComponent") is not 1)
                {
                    count++;
                }
            }
        }

        return count;
    }

    /// <summary>Reads a text of the current user.</summary>
    /// <param name="key">The key.</param>
    /// <param name="name">The value.</param>
    /// <returns>The text, or <see langword="null"/>.</returns>
    private static string? Read(string key, string name)
    {
        using var opened = Registry.CurrentUser.OpenSubKey(key);
        return opened?.GetValue(name) as string;
    }
}
