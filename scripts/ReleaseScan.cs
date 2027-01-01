// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Text.Json;

namespace ReactiveDB.Verification;

/// <summary>Checks Defender on a disposable runner before accepting any release files.</summary>
/// <param name="scanner">Absolute path to MpCmdRun.</param>
/// <param name="run">Runs a bounded process and captures both output streams.</param>
/// <param name="wait">Waits between attempts.</param>
internal sealed class ReleaseScan(string scanner, Func<string, string[], Task<(int Code, string Output)>> run, Func<TimeSpan, Task> wait)
{
    /// <summary>Only fixed commands go to Windows PowerShell. Release paths go directly to MpCmdRun.</summary>
    private const string Configure = """
        $ErrorActionPreference = 'Stop'
        $before = Get-MpPreference
        if ($before.CloudBlockLevel -ne 0) { throw 'Refusing to lower an existing cloud block level' }
        foreach ($path in $before.ExclusionPath) {
            Remove-MpPreference -ExclusionPath $path
        }
        Set-MpPreference -MAPSReporting Advanced -SubmitSamplesConsent NeverSend -CloudBlockLevel Default -DisableArchiveScanning $false -DisableBlockAtFirstSeen $false -DisableIOAVProtection $false
        """;

    /// <summary>Check the effective policy after updating, including policy overrides.</summary>
    private const string Verify = """
        $ErrorActionPreference = 'Stop'
        $p = Get-MpPreference
        $s = Get-MpComputerStatus
        [pscustomobject]@{
            Exclusions = [bool]($p.ExclusionPath -or $p.ExclusionExtension -or $p.ExclusionProcess -or $p.ExclusionIpAddress)
            Reporting = $p.MAPSReporting
            Samples = $p.SubmitSamplesConsent
            ArchiveDisabled = $p.DisableArchiveScanning
            FirstSeenDisabled = $p.DisableBlockAtFirstSeen
            IOAVDisabled = $p.DisableIOAVProtection
            Intelligence = $s.AntivirusSignatureVersion
            Engine = $s.AMEngineVersion
        } | ConvertTo-Json -Compress
        """;

    /// <summary>Checks the environment and command line before any system change.</summary>
    /// <param name="windows">Whether this host runs Windows.</param>
    /// <param name="actions">The GITHUB_ACTIONS value.</param>
    /// <param name="paths">Command line arguments.</param>
    /// <returns>Whether setup can start.</returns>
    internal static bool CanRun(bool windows, string? actions, string[] paths) =>
        windows && actions == "true" && paths.Length > 0 && !Array.Exists(paths, string.IsNullOrWhiteSpace);

    /// <summary>Rejects incomplete or overridden settings even when the cmdlets succeeded.</summary>
    /// <param name="json">Effective preferences and versions on the runner.</param>
    /// <returns>The active intelligence and engine versions.</returns>
    /// <exception cref="InvalidDataException">The scanner is not configured as required.</exception>
    internal static string CheckPolicy(string json)
    {
        const int advanced = 2;
        const int neverSend = 2;
        using var document = JsonDocument.Parse(json);
        var policy = document.RootElement;
        if (policy.GetProperty("Exclusions").GetBoolean()
            || policy.GetProperty("Reporting").GetInt32() != advanced
            || policy.GetProperty("Samples").GetInt32() != neverSend
            || policy.GetProperty("ArchiveDisabled").GetBoolean()
            || policy.GetProperty("FirstSeenDisabled").GetBoolean()
            || policy.GetProperty("IOAVDisabled").GetBoolean())
        {
            throw new InvalidDataException($"Unexpected Defender settings: {json}");
        }

        var intelligence = policy.GetProperty("Intelligence").GetString();
        var engine = policy.GetProperty("Engine").GetString();
        if (!Version.TryParse(intelligence, out _) || !Version.TryParse(engine, out _))
        {
            throw new InvalidDataException($"Missing or invalid Defender versions: {json}");
        }

        return $"Intelligence {intelligence}, engine {engine}";
    }

    /// <summary>Applies and checks protection, refreshes intelligence and requires cloud connectivity.</summary>
    /// <returns>The intelligence and engine versions.</returns>
    /// <exception cref="InvalidOperationException">The cloud is unreachable.</exception>
    internal async Task<string> PrepareAsync()
    {
        const int attempts = 4;
        const int retrySeconds = 3;
        var shell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        await RequireReadyAsync(shell, "-NoProfile", "-NonInteractive", "-Command", Configure);
        await RequireReadyAsync(scanner, "-SignatureUpdate");
        var policy = await RequireReadyAsync(shell, "-NoProfile", "-NonInteractive", "-Command", Verify);
        var versions = CheckPolicy(policy);
        for (var attempt = 1; attempt <= attempts; attempt++)
        {
            var result = await run(scanner, ["-ValidateMapsConnection"]);
            if (result.Code == 0)
            {
                return versions;
            }

            await Console.Error.WriteLineAsync($"Defender cloud attempt {attempt} failed ({result.Code}): {result.Output}");
            if (attempt < attempts)
            {
                await wait(TimeSpan.FromSeconds(retrySeconds));
            }
        }

        throw new InvalidOperationException("Cannot reach the Defender cloud.");
    }

    /// <summary>Requires a specific detection. Exit 2 alone can also indicate a scan error.</summary>
    /// <param name="write">Creates the test file in an isolated directory.</param>
    /// <returns>Completion of the proof and cleanup.</returns>
    /// <exception cref="InvalidDataException">The expected detection is missing.</exception>
    internal async Task ProveAsync(Action<string> write)
    {
        const int detected = 2;
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(root.FullName, "proof.com");
            write(path);
            var result = await CheckAsync(path);
            if (result.Code != detected || !result.Output.Contains("EICAR", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"Expected EICAR detection for {path}, got {result.Code}: {result.Output}");
            }
        }
        finally
        {
            await DirectoryCleanup.DeleteAsync(root);
        }
    }

    /// <summary>Scans the original input and every ZIP or package found under it.</summary>
    /// <param name="path">A file or directory to scan.</param>
    /// <returns>Completion of all scans.</returns>
    /// <exception cref="InvalidDataException">The target is absent or empty.</exception>
    internal async Task ScanAsync(string path)
    {
        path = Path.GetFullPath(path);
        var files = Directory.Exists(path) ? Directory.GetFiles(path, "*", SearchOption.AllDirectories) : [path];
        if (files.Length == 0 || !Array.TrueForAll(files, File.Exists))
        {
            throw new InvalidDataException($"Missing or empty scan target: {path}");
        }

        await RequireCleanAsync(path);
        foreach (var file in files)
        {
            var extension = Path.GetExtension(file);
            if (extension.Equals(".zip", StringComparison.OrdinalIgnoreCase) || extension.Equals(".nupkg", StringComparison.OrdinalIgnoreCase))
            {
                await ScanArchiveAsync(file);
            }
        }
    }

    /// <summary>Uses the framework's destination containment check and refuses alternative data streams and traversal.</summary>
    /// <param name="file">The archive to extract.</param>
    /// <returns>Completion of scanning and cleanup.</returns>
    /// <exception cref="InvalidDataException">The archive is unsafe or empty.</exception>
    private async Task ScanArchiveAsync(string file)
    {
        await Console.Out.WriteLineAsync($"Extracting {file}");
        var root = Directory.CreateTempSubdirectory();
        try
        {
            await using var archive = await ZipFile.OpenReadAsync(file);
            foreach (var entry in archive.Entries)
            {
                var name = entry.FullName.Replace('\\', '/');
                if (name.StartsWith('/') || name.Contains(':') || Array.Exists(name.Split('/'), static part => part.TrimEnd(' ') is ".." or "."))
                {
                    throw new InvalidDataException($"Unsafe entry in {file}: {name}");
                }
            }

            await archive.ExtractToDirectoryAsync(root.FullName);
            if (Directory.GetFiles(root.FullName, "*", SearchOption.AllDirectories).Length == 0)
            {
                throw new InvalidDataException($"Empty archive: {file}");
            }

            await RequireCleanAsync(root.FullName);
        }
        finally
        {
            await DirectoryCleanup.DeleteAsync(root);
        }
    }

    /// <summary>Reports the original scanner output, including threat and affected file.</summary>
    /// <param name="path">Absolute scan target.</param>
    /// <returns>Completion of a clean scan.</returns>
    /// <exception cref="InvalidDataException">Defender detected a threat or failed.</exception>
    private async Task RequireCleanAsync(string path)
    {
        var result = await CheckAsync(path);
        if (result.Code != 0 || result.Output.Contains("Threat :", StringComparison.OrdinalIgnoreCase) || result.Output.Contains("Threat:", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"Defender scan failed for {path} (exit {result.Code}): {result.Output}");
        }
    }

    /// <summary>Runs a custom scan without changing the artifacts.</summary>
    /// <param name="path">Absolute scan target.</param>
    /// <returns>Raw scan result.</returns>
    private async Task<(int Code, string Output)> CheckAsync(string path)
    {
        await Console.Out.WriteLineAsync($"Scanning {path}");
        return await run(scanner, ["-Scan", "-ScanType", "3", "-File", path, "-DisableRemediation"]);
    }

    /// <summary>Rejects every failed setup command, but first waits while Defender updates itself on a new runner.</summary>
    /// <param name="program">The executable.</param>
    /// <param name="arguments">Separate command arguments.</param>
    /// <returns>Captured output.</returns>
    /// <exception cref="InvalidOperationException">Setup failed.</exception>
    private async Task<string> RequireReadyAsync(string program, params string[] arguments)
    {
        const int attempts = 11;
        const int retrySeconds = 30;
        const string serviceUnavailable = "0x800106ba";
        const string updateInProgress = "0x80070652";
        var result = await run(program, arguments);
        for (var attempt = 1;
            attempt < attempts && result.Code != 0
                && (result.Output.Contains(serviceUnavailable, StringComparison.OrdinalIgnoreCase) || result.Output.Contains(updateInProgress, StringComparison.OrdinalIgnoreCase));
            attempt++)
        {
            await Console.Error.WriteLineAsync($"Defender is not ready, attempt {attempt}: {result.Output}");
            await wait(TimeSpan.FromSeconds(retrySeconds));
            result = await run(program, arguments);
        }

        await Console.Out.WriteLineAsync(result.Output);
        return result.Code == 0 ? result.Output : throw new InvalidOperationException($"{program} {arguments[0]} failed (exit {result.Code}): {result.Output}");
    }
}
