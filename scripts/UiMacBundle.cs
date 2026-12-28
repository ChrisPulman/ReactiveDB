// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;

namespace ReactiveDB.Verification;

/// <summary>Extracts and compares macOS packages and runs the Apple tools.</summary>
internal static class UiMacBundle
{
    /// <summary>The ticket of the notary service, which <c>stapler</c> stores as an ordinary file of the bundle.</summary>
    internal const string Ticket = "ReactiveDB.app/Contents/CodeResources";

    /// <summary>The list of all other files with their hashes, which belongs to the signature.</summary>
    private const string Seal = "ReactiveDB.app/Contents/_CodeSignature/CodeResources";

    /// <summary>Gets the runtime identifiers of the macOS packages.</summary>
    internal static string[] Runtimes { get; } = ["osx-x64", "osx-arm64"];

    /// <summary>Extracts a package like a user does, without extended attributes.</summary>
    /// <param name="archive">The archive.</param>
    /// <param name="runtime">The runtime identifier.</param>
    /// <param name="directory">The new directory.</param>
    /// <returns>The bundle.</returns>
    internal static async Task<string> ExtractAsync(string archive, string runtime, string directory)
    {
        _ = UiArchive.Read(archive, runtime);
        _ = Directory.CreateDirectory(directory);
        await using var compressed = File.OpenRead(archive);
        await using var expanded = new GZipStream(compressed, CompressionMode.Decompress);
        await TarFile.ExtractToDirectoryAsync(expanded, directory, overwriteFiles: false);
        return Path.Combine(directory, UiRelease.GetFolder(runtime));
    }

    /// <summary>Lists the programs and libraries of a bundle, the main program last.</summary>
    /// <param name="bundle">The bundle.</param>
    /// <returns>The full paths.</returns>
    internal static List<string> FindCode(string bundle)
    {
        const int MagicLength = 4;
        var main = Path.Combine(Path.GetDirectoryName(bundle)!, UiRelease.GetExecutable(Runtimes[0]).Replace('/', Path.DirectorySeparatorChar));
        var files = new List<string>();
        Span<byte> magic = stackalloc byte[MagicLength];
        foreach (var path in Directory.EnumerateFiles(bundle, "*", SearchOption.AllDirectories))
        {
            using var file = File.OpenRead(path);
            if (path != main && UiMacReport.IsCode(magic[..file.ReadAtLeast(magic, MagicLength, throwOnEndOfStream: false)]))
            {
                files.Add(path);
            }
        }

        files.Sort(StringComparer.Ordinal);
        files.Add(main);
        return files;
    }

    /// <summary>Requires that signing changed only signatures and added only the ticket.</summary>
    /// <param name="built">The archive of the build job.</param>
    /// <param name="final">The released archive.</param>
    /// <param name="runtime">The runtime identifier.</param>
    /// <param name="signature">The kind of signature.</param>
    /// <exception cref="InvalidDataException">Another file was added, removed or changed.</exception>
    internal static void Compare(string built, string final, string runtime, string signature)
    {
        if (signature == UiMacSwitch.DeveloperId)
        {
            CompareSigned(built, final, runtime);
        }
        else if (!File.ReadAllBytes(built).AsSpan().SequenceEqual(File.ReadAllBytes(final)))
        {
            throw new InvalidDataException($"The {runtime} package changed after the build.");
        }
    }

    /// <summary>Compares executable bytes after removing signatures from disposable extracted copies.</summary>
    /// <param name="built">The original archive.</param>
    /// <param name="final">The signed archive.</param>
    /// <param name="runtime">The runtime identifier.</param>
    /// <returns>The asynchronous verification.</returns>
    /// <exception cref="InvalidDataException">Executable bytes differ after removing signatures.</exception>
    internal static async Task CompareCodeAsync(string built, string final, string runtime)
    {
        var work = Directory.CreateTempSubdirectory("reactivedb-ui-code-");
        try
        {
            var before = await ExtractAsync(built, runtime, Path.Combine(work.FullName, "built"));
            var after = await ExtractAsync(final, runtime, Path.Combine(work.FullName, "final"));
            foreach (var original in FindCode(before))
            {
                var relative = Path.GetRelativePath(before, original);
                var signed = Path.Combine(after, relative);

                // Never remove a signature from an archive or from the bundle later verified or released.
                _ = await RunAsync("codesign", "--remove-signature", original);
                _ = await RunAsync("codesign", "--remove-signature", signed);
                await using var originalStream = File.OpenRead(original);
                await using var signedStream = File.OpenRead(signed);
                var originalHash = await SHA256.HashDataAsync(originalStream);
                var signedHash = await SHA256.HashDataAsync(signedStream);
                if (!CryptographicOperations.FixedTimeEquals(originalHash, signedHash))
                {
                    throw new InvalidDataException($"Executable payload '{relative}' of {runtime} changed during signing.");
                }
            }
        }
        finally
        {
            Directory.Delete(work.FullName, recursive: true);
        }
    }

    /// <summary>Runs a tool. Its arguments can contain passwords, so an error shows only the output.</summary>
    /// <param name="tool">The tool.</param>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The standard output and the error output.</returns>
    /// <exception cref="InvalidOperationException">The tool failed.</exception>
    internal static async Task<(string Output, string Error)> RunAsync(string tool, params string[] arguments)
    {
        using var process = Process.Start(new ProcessStartInfo(tool, arguments) { RedirectStandardOutput = true, RedirectStandardError = true })
            ?? throw new InvalidOperationException($"Cannot start {tool}.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
#if NET11_0_OR_GREATER
        var succeeded = await process.WaitForExitStatusAsync() is { ExitCode: 0, Signal: null, Canceled: false };
#else
        await process.WaitForExitAsync();
        var succeeded = process.ExitCode == 0;
#endif
        return succeeded
            ? (await output, await error)
            : throw new InvalidOperationException($"{tool} {arguments[0]} failed.{Environment.NewLine}{await output}{await error}");
    }

    /// <summary>Appends text to a file that the workflow runner reads.</summary>
    /// <param name="variable">The environment variable with the path. Nothing happens without it.</param>
    /// <param name="text">The text.</param>
    /// <returns>A task that completes after the text is written.</returns>
    internal static async Task ReportAsync(string variable, string text)
    {
        if (Environment.GetEnvironmentVariable(variable) is { Length: > 0 } path)
        {
            await File.AppendAllTextAsync(path, $"{text}\n");
        }
    }

    /// <summary>Determines whether a file is unchanged or can carry a signature.</summary>
    /// <param name="before">The file of the build job.</param>
    /// <param name="after">The released file.</param>
    /// <returns>Whether signing explains the difference. The signature of code is inside the file, so only codesign can check it.</returns>
    private static bool IsAllowed(UiFile before, UiFile after) =>
        before.Name == Seal
        || (UiMacReport.IsCode(before.Content) && UiMacReport.IsCode(after.Content))
        || before.Content.AsSpan().SequenceEqual(after.Content);

    /// <summary>Compares the files of a package that Apple signing changed.</summary>
    /// <param name="built">The archive of the build job.</param>
    /// <param name="final">The released archive.</param>
    /// <param name="runtime">The runtime identifier.</param>
    /// <exception cref="InvalidDataException">Another file was added, removed or changed, or the ticket is missing.</exception>
    private static void CompareSigned(string built, string final, string runtime)
    {
        var released = new Dictionary<string, UiFile>(StringComparer.Ordinal);
        foreach (var file in UiArchive.Read(final, runtime))
        {
            released.Add(file.Name, file);
        }

        if (!released.Remove(Ticket, out var ticket) || ticket.Content.Length == 0)
        {
            throw new InvalidDataException($"The {runtime} package has no notarisation ticket.");
        }

        foreach (var before in UiArchive.Read(built, runtime))
        {
            if (!released.Remove(before.Name, out var after) || before.Mode != after.Mode || !IsAllowed(before, after))
            {
                throw new InvalidDataException($"'{before.Name}' of {runtime} changed after the build.");
            }
        }

        if (released.Count != 0)
        {
            throw new InvalidDataException($"Files were added to {runtime} after the build: {string.Join(", ", released.Keys)}.");
        }
    }
}
