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
        var scanner = new ReleaseScan("fake", (_, _) => Task.FromResult(result));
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
        var scanner = new ReleaseScan("fake", (_, arguments) =>
        {
            if (arguments[0] == "-ValidateMapsConnection")
            {
                attempts++;
                return Task.FromResult((1, "Offline"));
            }

            return Task.FromResult((0, Policy));
        });
        await Assert.That(() => scanner.PrepareAsync()).Throws<InvalidOperationException>();
        await Assert.That(attempts).IsEqualTo(retries);
        var failed = new ReleaseScan("fake", static (_, _) => Task.FromResult((1, "Policy failure")));
        await Assert.That(() => failed.PrepareAsync()).Throws<InvalidOperationException>();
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
            var scanner = new ReleaseScan("fake", (_, arguments) =>
            {
                calls.Add(arguments);
                return Task.FromResult((code, code == detected ? evidence : string.Empty));
            });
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
            var contradictory = new ReleaseScan("fake", static (_, _) => Task.FromResult((0, evidence)));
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
            var scanner = new ReleaseScan("fake", (_, arguments) =>
            {
                var target = arguments[^pathOffset];
                targets.Add(target);
                return Task.FromResult((File.Exists(Path.Combine(target, library)) ? detected : 0, "Inner detection"));
            });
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
}
