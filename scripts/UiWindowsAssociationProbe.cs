// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Windows.Automation;
using Microsoft.Win32;

namespace ReactiveDB.Verification;

/// <summary>Reads Windows shell state and opens a document through its registered verb on the disposable runner.</summary>
[SupportedOSPlatform("windows")]
internal static partial class UiWindowsAssociationProbe
{
    /// <summary>The registered file extension.</summary>
    private const string Extension = ".dbrx";

    /// <summary>The shell's per-user state for the extension.</summary>
    private const string FileExts = @"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\.dbrx";

    /// <summary>Reads the merged extension, protected choice presence and effective shell handler.</summary>
    /// <returns>The observed association.</returns>
    internal static UiAssociationEvidence ReadAssociation()
    {
        using var extension = Registry.ClassesRoot.OpenSubKey(Extension);
        using var choices = extension?.OpenSubKey("OpenWithProgids");
        using var userProgIds = Registry.CurrentUser.OpenSubKey($@"{FileExts}\OpenWithProgids");
        using var userChoice = Registry.CurrentUser.OpenSubKey($@"{FileExts}\UserChoice");
        using var command = Registry.ClassesRoot.OpenSubKey($@"{UiAssociationEvidence.ProgramId}\shell\open\command");
        HashSet<string> programIds = [with(StringComparer.OrdinalIgnoreCase), .. choices?.GetValueNames() ?? [], .. userProgIds?.GetValueNames() ?? []];
        return new(
            extension?.GetValue(string.Empty) as string,
            [.. programIds],
            HasOpenWithList(extension),
            userChoice is not null,
            command?.GetValue(string.Empty) as string,
            ResolveExecutable());
    }

    /// <summary>Invokes Windows ShellExecute on the full path to a generated database.</summary>
    /// <param name="path">The document to open.</param>
    /// <param name="token">The phase deadline.</param>
    /// <returns>Completion when the shell accepts the document.</returns>
    internal static async Task OpenAsync(string path, CancellationToken token)
    {
        const int lastShellError = 32;
        var status = await Task.Run(() => NativeMethods.ShellExecute(0, "open", path, null, null, 1).ToInt64(), token).WaitAsync(token);
        UiInstallation.Require(status > lastShellError, $"ShellExecute could not open '{path}' (shell result {status}).");
    }

    /// <summary>Looks for the source rows in the original window and the paths saved by the application.</summary>
    /// <param name="process">The process returned by the first shell open.</param>
    /// <param name="token">The phase deadline.</param>
    /// <returns>The current process, window and source observations.</returns>
    internal static async Task<UiShellOpenEvidence> ReadOpenAsync(Process process, CancellationToken token)
    {
        process.Refresh();
        UiInstallation.Require(!process.HasExited, "The process from the first shell open exited.");
        var window = process.MainWindowHandle;
        var ids = ProcessIds();
        var paths = await ReadPathsAsync(token);
        var sources = window == 0 ? [] : await Task.Run(() => ReadSources(window), token).WaitAsync(token);
        return new(ids, window.ToInt64(), paths, sources);
    }

    /// <summary>Gets the IDs of all processes with the application name.</summary>
    /// <returns>The running process IDs.</returns>
    internal static int[] ProcessIds()
    {
        var processes = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(UiInstallation.Program));
        try
        {
            return Array.ConvertAll(processes, static process => process.Id);
        }
        finally
        {
            foreach (var process in processes)
            {
                process.Dispose();
            }
        }
    }

    /// <summary>Checks the merged registration and per-user Open With history.</summary>
    /// <param name="extension">The merged extension key.</param>
    /// <returns>Whether either location lists an application.</returns>
    private static bool HasOpenWithList(RegistryKey? extension)
    {
        using var openWith = extension?.OpenSubKey("OpenWithList");
        using var userOpenWith = Registry.CurrentUser.OpenSubKey($@"{FileExts}\OpenWithList");
        return openWith is { SubKeyCount: not 0 } or { ValueCount: not 0 } || userOpenWith is { ValueCount: not 0 };
    }

    /// <summary>Reads exact paths from the app's atomically replaced settings file.</summary>
    /// <param name="token">The phase deadline.</param>
    /// <returns>The recent paths.</returns>
    private static async Task<string[]> ReadPathsAsync(CancellationToken token)
    {
        await using var stream = new FileStream(UiInstallation.Settings, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var settings = await JsonDocument.ParseAsync(stream, cancellationToken: token);
        if (!settings.RootElement.TryGetProperty("Recent", out var recent))
        {
            return [];
        }

        var paths = new List<string>();
        foreach (var source in recent.EnumerateArray())
        {
            paths.Add(source.GetProperty("Location").GetString()!);
        }

        return [.. paths];
    }

    /// <summary>Reads live top-level data source rows inside the Explorer of one window.</summary>
    /// <param name="window">The application's main window.</param>
    /// <returns>The accessible row names.</returns>
    private static string[] ReadSources(nint window)
    {
        var explorer = AutomationElement.FromHandle(window).FindFirst(
            TreeScope.Descendants,
            new AndCondition(
                new PropertyCondition(AutomationElement.NameProperty, "Explorer"),
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.List)));
        if (explorer is null)
        {
            return [];
        }

        var sources = explorer.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem));
        var names = new List<string>();
        foreach (AutomationElement row in sources)
        {
            var name = row.Current.Name;
            if (name.Contains(", data source, ", StringComparison.Ordinal) && name.EndsWith(", level 1", StringComparison.Ordinal))
            {
                names.Add(name);
            }
        }

        return [.. names];
    }

    /// <summary>Asks Windows to resolve the open verb without falling back to the Unknown ProgID.</summary>
    /// <returns>The effective executable, or null when the extension has no executable handler.</returns>
    private static unsafe string? ResolveExecutable()
    {
        const uint ignoreUnknown = 0x400;
        const uint executable = 2;
        const int insufficientBuffer = 1;
        const int noAssociation = unchecked((int)0x80070483);
        const int fileNotFound = unchecked((int)0x80070002);
        uint size = 0;
        var result = NativeMethods.AssocQueryString(ignoreUnknown, executable, Extension, "open", null, ref size);
        if (result is noAssociation or fileNotFound)
        {
            return null;
        }

        UiInstallation.Require(result == insufficientBuffer && size != 0, $"Cannot size the .dbrx shell handler (HRESULT 0x{result:X8}).");
        var text = new char[checked((int)size)];
        fixed (char* buffer = text)
        {
            result = NativeMethods.AssocQueryString(ignoreUnknown, executable, Extension, "open", buffer, ref size);
        }

        UiInstallation.Require(result == 0, $"Cannot read the .dbrx shell handler (HRESULT 0x{result:X8}).");
        return new(text.AsSpan(0, checked((int)size - 1)));
    }

    /// <summary>Unicode shell APIs for the current Windows user.</summary>
    private static partial class NativeMethods
    {
        /// <summary>Opens a document through its Windows association.</summary>
        /// <param name="window">The owner window, or zero.</param>
        /// <param name="verb">The shell verb.</param>
        /// <param name="file">The exact document path.</param>
        /// <param name="parameters">Optional command parameters.</param>
        /// <param name="directory">Optional working directory.</param>
        /// <param name="show">The window show setting.</param>
        /// <returns>A shell status, greater than 32 on success.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("shell32.dll", EntryPoint = "ShellExecuteW", StringMarshalling = StringMarshalling.Utf16)]
        internal static partial nint ShellExecute(nint window, string verb, string file, string? parameters, string? directory, int show);

        /// <summary>Reads a string for a shell association.</summary>
        /// <param name="flags">Association lookup flags.</param>
        /// <param name="kind">The requested string type.</param>
        /// <param name="association">The extension.</param>
        /// <param name="verb">The shell verb.</param>
        /// <param name="text">The buffer for the result.</param>
        /// <param name="size">The buffer length, updated with the string length including the null terminator.</param>
        /// <returns>An HRESULT.</returns>
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [LibraryImport("shlwapi.dll", EntryPoint = "AssocQueryStringW", StringMarshalling = StringMarshalling.Utf16)]
        internal static unsafe partial int AssocQueryString(uint flags, uint kind, string association, string verb, char* text, ref uint size);
    }
}
