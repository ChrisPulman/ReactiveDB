// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using SafeSign.Formats.Msi;
using SafeSign.Signing;

namespace ReactiveDB.Verification;

/// <summary>Signs the Windows installers in one signing session.</summary>
internal static class UiInstallerSigner
{
    /// <summary>Signs copies of all installers and checks that nothing else changed.</summary>
    /// <param name="input">The directory with the unsigned installers. It is not changed.</param>
    /// <param name="output">The directory for the signed installers, which must not exist.</param>
    /// <param name="version">The release version.</param>
    /// <param name="session">The signing session.</param>
    /// <param name="log">Receives the name of each file.</param>
    /// <returns>A task that completes after all files are written.</returns>
    /// <exception cref="InvalidDataException">An installer is missing, or signing changed its content.</exception>
    /// <exception cref="IOException">The output directory exists.</exception>
    internal static async Task SignAsync(string input, string output, string version, SigningSession session, TextWriter log)
    {
        UiInstaller.ValidateInventory(input, version);
        if (Path.Exists(output))
        {
            throw new IOException($"'{output}' already exists.");
        }

        _ = Directory.CreateDirectory(output);
        var signer = new MsiFileSigner();
        foreach (var runtime in UiInstaller.Runtimes)
        {
            var name = UiInstaller.GetName(version, runtime);
            var original = Path.Combine(input, name);
            var target = Path.Combine(output, name);
            File.Copy(original, target);
            await signer.SignAsync(new(target, target, session), CancellationToken.None);
            if (!UiInstallerSignature.IsSignedVersionOf(await File.ReadAllBytesAsync(original), await File.ReadAllBytesAsync(target)))
            {
                throw new InvalidDataException($"Signing changed the content of '{name}'.");
            }

            await log.WriteLineAsync($"Signed {name}");
        }
    }
}
