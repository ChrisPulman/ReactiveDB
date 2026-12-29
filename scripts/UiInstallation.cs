// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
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

    /// <summary>The name of the application, its folders and its shortcut.</summary>
    private const string Name = "ReactiveDB";

    /// <summary>The command that opens a database. Only the application registers it.</summary>
    private const string Command = @"Software\Classes\ReactiveDB.Database\shell\open\command";

    /// <summary>Windows needs more time on a busy runner.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(2);

    /// <summary>The time between two looks at the application.</summary>
    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(500);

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
    /// <param name="action">The action, such as <c>/i</c>.</param>
    /// <param name="installer">The installer.</param>
    /// <param name="expected">The expected exit code. Zero also means that Windows does not have to restart.</param>
    /// <returns>A task that completes after the change.</returns>
    /// <exception cref="InvalidOperationException">The result is different.</exception>
    internal static async Task RunAsync(string action, string installer, int expected = 0)
    {
        const int shown = 200;
        var log = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            using var process = Process.Start("msiexec.exe", [action, installer, "/qn", "/norestart", "/l*v", log]);
            var status = (await process.WaitForExitStatusAsync()).ExitCode;
            var text = await File.ReadAllLinesAsync(log);
            if (status != expected)
            {
                foreach (var line in text.AsSpan(Math.Max(0, text.Length - shown)).ToArray())
                {
                    await Console.Out.WriteLineAsync(line);
                }

                throw new InvalidOperationException($"msiexec {action} {Path.GetFileName(installer)} ended with {status} instead of {expected}.");
            }

            // The installer ignores errors of the application, so that a removal always succeeds. The check must not ignore them.
            if (Array.Find(text, static line => line.Contains("returned actual error code", StringComparison.Ordinal)) is { } problem)
            {
                throw new InvalidOperationException($"The application failed during the installation: {problem}");
            }
        }
        finally
        {
            File.Delete(log);
        }
    }

    /// <summary>Starts the installed application and waits until it has a window and has registered itself.</summary>
    /// <returns>The running application.</returns>
    /// <exception cref="InvalidOperationException">The application ended or did not register itself.</exception>
    internal static async Task<Process> StartAsync()
    {
        var path = Path.Combine(Folder, Program);
        var process = Process.Start(new ProcessStartInfo(path) { UseShellExecute = false }) ?? throw new InvalidOperationException($"Cannot start '{path}'.");
        var start = Stopwatch.GetTimestamp();
        using var timer = new PeriodicTimer(Step);
        while (process.MainWindowHandle == 0 || Read(Command, string.Empty) != $"\"{path}\" \"%1\"")
        {
            if (process.HasExited || Stopwatch.GetElapsedTime(start) > Limit)
            {
                throw new InvalidOperationException($"The installed application did not open its window and register itself. It has {(process.HasExited ? "ended" : "not ended")}.");
            }

            _ = await timer.WaitForNextTickAsync();
            process.Refresh();
        }

        return process;
    }

    /// <summary>Requires that the application has ended in the normal way.</summary>
    /// <param name="process">The application.</param>
    /// <returns>A task that completes after the end.</returns>
    /// <exception cref="InvalidOperationException">Windows had to end the application.</exception>
    internal static async Task RequireEndedAsync(Process process)
    {
        var status = (await process.WaitForExitStatusAsync().WaitAsync(Limit)).ExitCode;
        if (status != 0)
        {
            throw new InvalidOperationException($"The application was not closed in the normal way. It ended with {status}.");
        }
    }

    /// <summary>Leaves what an update of the application itself leaves: changed files, new files, an inventory and an unfinished transaction.</summary>
    /// <returns>A task that completes after all files are written.</returns>
    internal static async Task SimulateUpdateAsync()
    {
        // Each line has the digest before and after a change. A file of the inventory has no change, and a new file has no digest before.
        var before = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in Directory.GetFiles(Folder, "*", SearchOption.AllDirectories))
        {
            before.Add(Path.GetRelativePath(Folder, path), await HashAsync(path));
        }

        foreach (var (name, content) in ((string, byte[])[])[("e_sqlite3.dll", "updated"u8.ToArray()), ("added.dll", "added"u8.ToArray()), (Path.Combine("data", "added.txt"), "nested"u8.ToArray())])
        {
            var path = Path.Combine(Folder, name);
            _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllBytesAsync(path, content);
        }

        // Like the updater, it lists every file of the release with the separators of Windows, also the files that the package has too.
        var inventory = new StringBuilder();
        var journal = new StringBuilder();
        foreach (var path in Directory.GetFiles(Folder, "*", SearchOption.AllDirectories))
        {
            var name = Path.GetRelativePath(Folder, path);
            var digest = await HashAsync(path);
            _ = inventory.AppendLine($"{digest}\t-\t{name}");
            if (name != Program)
            {
                _ = journal.AppendLine($"{before.GetValueOrDefault(name, "-")}\t{digest}\t{name}");
            }
        }

        // The inventory changes before the program, which is always the last file.
        var list = Path.Combine(Folder, Inventory);
        await File.WriteAllTextAsync(list, inventory.ToString());
        _ = journal.AppendLine($"-\t{await HashAsync(list)}\t{Inventory}").AppendLine($"{before[Program]}\t{before[Program]}\t{Program}");
        var transaction = $"{Folder}.reactivedb-update";
        _ = Directory.CreateDirectory(transaction);
        await File.WriteAllTextAsync($"{transaction}.owner", Folder);
        await File.WriteAllTextAsync(Path.Combine(transaction, "journal"), journal.ToString());

        // The updater keeps its downloads here.
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.Combine(Folder, Program).ToUpperInvariant())));
        var download = Directory.CreateDirectory(Path.Combine(Data, "Updates", key, "download")).FullName;
        await File.WriteAllTextAsync(Path.Combine(download, Program), "download");
    }

    /// <summary>Requires exactly the files and the registration of a package.</summary>
    /// <param name="version">The version that Windows shows.</param>
    /// <param name="files">The files by their path below the folder.</param>
    /// <returns>A task that completes after the check.</returns>
    /// <exception cref="InvalidOperationException">The installation is different.</exception>
    internal static async Task RequireInstalledAsync(string version, Dictionary<string, byte[]> files)
    {
        var installed = Directory.GetFiles(Folder, "*", SearchOption.AllDirectories);
        foreach (var path in installed)
        {
            var name = Path.GetRelativePath(Folder, path).Replace('\\', '/');
            Require(files.TryGetValue(name, out var content) && (await File.ReadAllBytesAsync(path)).AsSpan().SequenceEqual(content), $"'{name}' is not a file of the package.");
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

    /// <summary>Hashes a file like the updater.</summary>
    /// <param name="path">The file.</param>
    /// <returns>The digest.</returns>
    private static async Task<string> HashAsync(string path) => Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(path)));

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
