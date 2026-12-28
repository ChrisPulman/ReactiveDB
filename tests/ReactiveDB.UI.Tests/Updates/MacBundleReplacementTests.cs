// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using ReactiveDB.UI.Updates;

namespace ReactiveDB.UI.Tests.Updates;

/// <summary>Exercises Apple's actual signing, APFS exchange and post-update executable loading.</summary>
public sealed class MacBundleReplacementTests
{
    /// <summary>Pause between two checks of a started application.</summary>
    private const int PollMilliseconds = 250;

    /// <summary>Native signature verifier.</summary>
    private const string Codesign = "/usr/bin/codesign";

    /// <summary>Native inode lookup.</summary>
    private const string StatTool = "/usr/bin/stat";

    /// <summary>The complete release bundle.</summary>
    private const string Bundle = "ReactiveDB.app";

    /// <summary>The executable in both the native fixture and a packaged release.</summary>
    private const string Executable = "Contents/MacOS/ReactiveDB.UI";

    /// <summary>Checks native signatures and exchange on each Mac architecture, optionally using the actual release archive.</summary>
    /// <returns>The completed assertions.</returns>
    [Test]
    public async Task NativeBundleReplacementVerifiesAndLaunchesAgain()
    {
        if (!OperatingSystem.IsMacOS())
        {
            // The complete portable replacement cases run on these platforms in BundleReplacementTests.
            await Assert.That(OperatingSystem.IsLinux() || OperatingSystem.IsWindows()).IsTrue();
            return;
        }

        using var directory = new TemporaryDirectory();
        var rid = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "osx-arm64" : "osx-x64";
        var supplied = Environment.GetEnvironmentVariable("REACTIVEDB_MAC_UPDATE_ARCHIVE");
        var archive = supplied ?? await CreateNativeArchiveAsync(directory);
        var installation = Directory.CreateDirectory(directory.File("installation")).FullName;
        var root = Path.Combine(installation, Bundle);
        UpdateArchive.Extract(archive, installation, rid);
        var marker = Path.Combine(root, "Contents/Resources/previous-release-proof");
        _ = Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
        await File.WriteAllTextAsync(marker, "Only the previous signed release contains this resource.");
        _ = await RunAsync(Codesign, "--force", "--timestamp=none", "--sign", "-", root);
        await VerifyAsync(root);
        await LaunchAsync(root, supplied is not null);

        var volumes = await RunAsync("/bin/df", "-P", installation);
        var device = volumes.Split('\n', StringSplitOptions.RemoveEmptyEntries)[1].Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
        var filesystem = await RunAsync("/usr/sbin/diskutil", "info", "-plist", device);
        await Assert.That(filesystem).Contains("<string>apfs</string>");
        var originalInode = await RunAsync(StatTool, "-f", "%i", root);
        var displaced = Path.Combine($"{root}.reactivedb-update", "bundle-tree");
        await using var input = File.OpenRead(archive);
        var digest = Convert.ToHexString(await SHA256.HashDataAsync(input));
        Replacement.Apply(root, new("2.0.0", archive, digest), rid);

        // Apply uses renamex_np(RENAME_SWAP) without a portable fallback on macOS. Its directory fsync calls must also succeed.
        await Assert.That(await RunAsync(StatTool, "-f", "%i", root)).IsNotEqualTo(originalInode);
        await Assert.That(await RunAsync(StatTool, "-f", "%i", displaced)).IsEqualTo(originalInode);
        await Assert.That(File.Exists(marker)).IsFalse();
        await Assert.That(File.Exists(Path.Combine(displaced, "Contents/Resources/previous-release-proof"))).IsTrue();
        await Assert.That(Replacement.Pending(root)).IsTrue();
        await VerifyAsync(root);
        await VerifyAsync(displaced);

        await LaunchAsync(root, supplied is not null);
        if (supplied is null)
        {
            // The tiny native fixture has no application lifecycle; real UI archives must confirm through their own startup.
            await Assert.That(Replacement.Recover(root)).IsFalse();
            Replacement.Confirm(root);
        }

        await Assert.That(Replacement.Pending(root)).IsFalse();
        await VerifyAsync(root);
        await LaunchAsync(root, supplied is not null);
        await Assert.That(Replacement.Pending(root)).IsFalse();
        await Assert.That(File.Exists(marker)).IsFalse();
        var saved = Directory.GetDirectories(installation, $"{Bundle}.saved-*");
        await Assert.That(saved.Length).IsEqualTo(1);
        await VerifyAsync(saved[0]);
    }

    /// <summary>Makes a real ad hoc signed bundle from an Apple Mach-O executable, without a compiler or signing identity.</summary>
    /// <param name="directory">Private working directory.</param>
    /// <returns>A complete signed release archive.</returns>
    private static async Task<string> CreateNativeArchiveAsync(TemporaryDirectory directory)
    {
        var layout = Directory.CreateDirectory(directory.File("layout")).FullName;
        var root = Directory.CreateDirectory(Path.Combine(layout, Bundle)).FullName;
        var executable = Path.Combine(root, Executable);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(executable)!);
        File.Copy("/bin/echo", executable);
        if (OperatingSystem.IsMacOS())
        {
            File.SetUnixFileMode(executable, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        await File.WriteAllTextAsync(Path.Combine(root, "Contents/Info.plist"), """
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0"><dict>
            <key>CFBundleExecutable</key><string>ReactiveDB.UI</string>
            <key>CFBundleIdentifier</key><string>io.github.chrispulman.reactivedb.update-proof</string>
            <key>CFBundlePackageType</key><string>APPL</string>
            <key>CFBundleVersion</key><string>2.0.0</string>
            </dict></plist>
            """);
        _ = await RunAsync(Codesign, "--force", "--timestamp=none", "--sign", "-", root);
        var archive = directory.File("native.tar.gz");
        await using var file = File.Create(archive);
        await using var compressed = new GZipStream(file, CompressionMode.Compress);
        await TarFile.CreateFromDirectoryAsync(layout, compressed, includeBaseDirectory: false);
        return archive;
    }

    /// <summary>Requires strict verification of every signed object and resource.</summary>
    /// <param name="root">Signed bundle.</param>
    /// <returns>The verification completion.</returns>
    private static async Task VerifyAsync(string root) =>
        _ = await RunAsync(Codesign, "--verify", "--strict", "--deep", "--verbose=2", root);

    /// <summary>Loads the updated executable again, allowing a real UI to confirm its own startup.</summary>
    /// <param name="root">Installed bundle.</param>
    /// <param name="desktop">Whether the archive contains the actual desktop application.</param>
    /// <returns>The launch assertions.</returns>
    /// <exception cref="InvalidOperationException">The application failed to start.</exception>
    private static async Task LaunchAsync(string root, bool desktop)
    {
        var path = Path.Combine(root, Executable);
        if (!desktop)
        {
            await Assert.That(await RunAsync(path, "updated executable loaded")).IsEqualTo("updated executable loaded\n");
            return;
        }

        using var process = Process.Start(new ProcessStartInfo(path) { UseShellExecute = false })
            ?? throw new InvalidOperationException("The packaged application could not start.");
        try
        {
            // A failing start ends the process soon. A running update must also be confirmed, which can take longer on a slow computer.
            const int stableSeconds = 20;
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(TestHangGuard.Seconds));
            var started = Stopwatch.GetTimestamp();
            while (!process.HasExited && (Stopwatch.GetElapsedTime(started) < TimeSpan.FromSeconds(stableSeconds) || Replacement.Pending(root)))
            {
                await Task.Delay(TimeSpan.FromMilliseconds(PollMilliseconds), limit.Token);
            }

            await Assert.That(process.HasExited).IsFalse();
            await Assert.That(Replacement.Pending(root)).IsFalse();
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync();
            }
        }
    }

    /// <summary>Runs one native tool with bounded completion and preserves diagnostics on failure.</summary>
    /// <param name="tool">Native executable.</param>
    /// <param name="arguments">Individual arguments.</param>
    /// <returns>The standard output.</returns>
    /// <exception cref="InvalidOperationException">The tool failed.</exception>
    private static async Task<string> RunAsync(string tool, params string[] arguments)
    {
        var start = new ProcessStartInfo(tool) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException($"Could not start '{tool}'.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        const int timeoutSeconds = TestHangGuard.Seconds;
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
        try
        {
            await process.WaitForExitAsync(limit.Token);
        }
        catch
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            throw;
        }

#if NET11_0_OR_GREATER
        var success = await process.WaitForExitStatusAsync() is { ExitCode: 0, Signal: null, Canceled: false };
#else
        var success = process.ExitCode == 0;
#endif
        if (!success)
        {
            throw new InvalidOperationException($"'{tool}' failed: {await error}");
        }

        _ = await error;
        return await output;
    }
}
