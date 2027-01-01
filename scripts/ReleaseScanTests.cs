// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Verification;

/// <summary>Exercises the gate with simulated process results and inert files only.</summary>
public sealed class ReleaseScanTests
{
    /// <summary>Simulated preference and version readback.</summary>
    private const string Policy = """
        {"Exclusions":false,"Reporting":2,"Samples":2,"ArchiveDisabled":false,"FirstSeenDisabled":false,"IOAVDisabled":false,"Intelligence":"1.2.3.4","Engine":"5.6.7.8"}
        """;

    /// <summary>Rejects ineffective policy and missing versions.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task ChecksEffectivePolicyAsync()
    {
        await Assert.That(ReleaseScan.CheckPolicy(Policy)).Contains("5.6.7.8");
        foreach (var property in new[] { "Exclusions", "ArchiveDisabled", "FirstSeenDisabled", "IOAVDisabled" })
        {
            var invalid = Policy.Replace($"\"{property}\":false", $"\"{property}\":true", StringComparison.Ordinal);
            await Assert.That(() => ReleaseScan.CheckPolicy(invalid)).Throws<InvalidDataException>();
        }

        foreach (var property in new[] { "Reporting", "Samples" })
        {
            var invalid = Policy.Replace($"\"{property}\":2", $"\"{property}\":0", StringComparison.Ordinal);
            await Assert.That(() => ReleaseScan.CheckPolicy(invalid)).Throws<InvalidDataException>();
        }

        await Assert.That(static () => ReleaseScan.CheckPolicy(Policy.Replace("1.2.3.4", string.Empty, StringComparison.Ordinal))).Throws<InvalidDataException>();
    }

    /// <summary>Only Actions on Windows with nonblank paths may change settings.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task RequiresWindowsActionsAndPathsAsync()
    {
        const string enabled = "true";
        string[] paths = ["one", "two"];
        await Assert.That(ReleaseScan.CanRun(false, enabled, paths)).IsFalse();
        await Assert.That(ReleaseScan.CanRun(true, null, paths)).IsFalse();
        await Assert.That(ReleaseScan.CanRun(true, "false", paths)).IsFalse();
        await Assert.That(ReleaseScan.CanRun(true, enabled, [])).IsFalse();
        await Assert.That(ReleaseScan.CanRun(true, enabled, ["one", " "])).IsFalse();
        await Assert.That(ReleaseScan.CanRun(true, enabled, paths)).IsTrue();
    }

    /// <summary>An error, clean result or unrelated detection cannot prove the scanner.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task RequiresNamedDetectionAndCleansUpAsync()
    {
        const int detected = 2;
        const string proof = "Threat: Virus:DOS/EICAR_Test_File";
        var path = string.Empty;
        var result = (0, proof);
        var scanner = new ReleaseScan("fake", (_, _) => Task.FromResult(result), NoWait);
        await Assert.That(() => scanner.ProveAsync(Write)).Throws<InvalidDataException>();
        await Assert.That(Directory.Exists(Path.GetDirectoryName(path))).IsFalse();
        result = (detected, "Scan error");
        await Assert.That(() => scanner.ProveAsync(Write)).Throws<InvalidDataException>();
        result = (detected, proof);
        await scanner.ProveAsync(Write);
        await Assert.That(Directory.Exists(Path.GetDirectoryName(path))).IsFalse();

        void Write(string target)
        {
            path = target;
            File.WriteAllText(target, "ordinary text");
        }
    }

    /// <summary>Setup errors and persistent connectivity failures stop the gate.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task RequiresSetupAndCloudAsync()
    {
        const int retries = 4;
        var attempts = 0;
        var scanner = new ReleaseScan(
            "fake",
            (_, arguments) =>
            {
                if (arguments[0] == "-ValidateMapsConnection")
                {
                    attempts++;
                    return Task.FromResult((1, "Offline"));
                }

                return Task.FromResult((0, Policy));
            },
            NoWait);
        await Assert.That(() => scanner.PrepareAsync()).Throws<InvalidOperationException>();
        await Assert.That(attempts).IsEqualTo(retries);
        var failed = new ReleaseScan("fake", static (_, _) => Task.FromResult((1, "Policy failure")), NoWait);
        await Assert.That(() => failed.PrepareAsync()).Throws<InvalidOperationException>();
    }

    /// <summary>Waits while Defender updates itself, but only for a limited time and only for the two known errors.</summary>
    /// <param name="error">Output of the failed command.</param>
    /// <param name="failures">Failures before the command succeeds.</param>
    /// <param name="calls">Expected attempts of the first command.</param>
    /// <param name="ready">Whether setup succeeds.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments("HRESULT 0x800106ba,Get-MpPreference", 2, 3, true)]
    [Arguments("Signature Update failed with hr=0x80070652", 2, 3, true)]
    [Arguments("HRESULT 0x800106BA", 100, 11, false)]
    [Arguments("Access denied", 1, 1, false)]
    public async Task WaitsForDefenderAsync(string error, int failures, int calls, bool ready)
    {
        var attempts = 0;
        var waits = 0;
        string? first = null;
        var scanner = new ReleaseScan(
            "fake",
            (program, _) =>
            {
                first ??= program;
                if (program != first)
                {
                    return Task.FromResult((0, Policy));
                }

                attempts++;
                return Task.FromResult(attempts <= failures ? (1, error) : (0, Policy));
            },
            _ =>
            {
                waits++;
                return Task.CompletedTask;
            });
        if (ready)
        {
            await Assert.That(await scanner.PrepareAsync()).Contains("1.2.3.4");

            // The same program also reads the settings back after the update.
            await Assert.That(attempts).IsEqualTo(calls + 1);
        }
        else
        {
            await Assert.That(() => scanner.PrepareAsync()).Throws<InvalidOperationException>();
            await Assert.That(attempts).IsEqualTo(calls);
        }

        await Assert.That(waits).IsEqualTo(calls - 1);
    }

    /// <summary>Only zero accepts a release file. Preserve both the path and the scanner's evidence.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task RejectsMissingEmptyThreatAndUnknownAsync()
    {
        const int detected = 2;
        const int unknown = 47;
        const string evidence = "Threat: TestDetection File: library.dll";
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(root.FullName, "a & b.msi");
            var code = 0;
            var calls = new List<string[]>();
            var scanner = new ReleaseScan(
                "fake",
                (_, arguments) =>
                {
                    calls.Add(arguments);
                    return Task.FromResult((code, code == detected ? evidence : string.Empty));
                },
                NoWait);
            await Assert.That(() => scanner.ScanAsync(path)).Throws<InvalidDataException>();
            await Assert.That(() => scanner.ScanAsync(root.FullName)).Throws<InvalidDataException>();
            await Assert.That(calls).IsEmpty();
            await File.WriteAllTextAsync(path, "installer");
            await scanner.ScanAsync(path);
            string[] expected = ["-Scan", "-ScanType", "3", "-File", path, "-DisableRemediation"];
            await Assert.That(calls[0].AsSpan().SequenceEqual(expected)).IsTrue();
            code = detected;
            var error = await Assert.That(() => scanner.ScanAsync(path)).Throws<InvalidDataException>();
            await Assert.That(error?.Message).Contains(evidence);
            await Assert.That(error?.Message).Contains(path);
            var contradictory = new ReleaseScan("fake", static (_, _) => Task.FromResult((0, evidence)), NoWait);
            await Assert.That(() => contradictory.ScanAsync(path)).Throws<InvalidDataException>();
            code = unknown;
            await Assert.That(() => scanner.ScanAsync(path)).Throws<InvalidDataException>();
        }
        finally
        {
            await DirectoryCleanup.DeleteAsync(root);
        }
    }

    /// <summary>Scan extracted files as well as their container and reject traversal.</summary>
    /// <param name="extension">Archive type.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments(".NUPKG")]
    [Arguments(".zip")]
    public async Task ChecksArchiveAsync(string extension)
    {
        const int pathOffset = 2;
        const int detected = 2;
        const string library = "library.dll";
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(root.FullName, $"sample{extension}");
            var targets = new List<string>();
            var scanner = new ReleaseScan(
                "fake",
                (_, arguments) =>
                {
                    var target = arguments[^pathOffset];
                    targets.Add(target);
                    return Task.FromResult((File.Exists(Path.Combine(target, library)) ? detected : 0, "Inner detection"));
                },
                NoWait);
            await using (var archive = await ZipFile.OpenAsync(path, ZipArchiveMode.Create))
            {
                _ = archive.CreateEntry(library);
            }

            await Assert.That(() => scanner.ScanAsync(root.FullName)).Throws<InvalidDataException>();
            await Assert.That(targets[0]).IsEqualTo(root.FullName);
            await Assert.That(Directory.Exists(targets[1])).IsFalse();
            await using (var archive = await ZipFile.OpenAsync(path, ZipArchiveMode.Update))
            {
                _ = archive.CreateEntry("../unsafe");
            }

            await Assert.That(() => scanner.ScanAsync(path)).Throws<InvalidDataException>();
        }
        finally
        {
            await DirectoryCleanup.DeleteAsync(root);
        }
    }

    /// <summary>Continues at once.</summary>
    /// <param name="time">Requested time.</param>
    /// <returns>Completion.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task NoWait(TimeSpan time) => Task.CompletedTask;
}
