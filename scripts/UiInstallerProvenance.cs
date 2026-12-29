// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.Versioning;

namespace ReactiveDB.Verification;

/// <summary>Binds the signed installers to the installers of the build and to the signed archives.</summary>
internal static class UiInstallerProvenance
{
    /// <summary>Checks the inventory, that signing changed nothing except the signature, and that each installer has exactly the files of its archive.</summary>
    /// <param name="archives">The directory with the signed release.</param>
    /// <param name="input">The directory with the unsigned installers.</param>
    /// <param name="output">The directory with the signed installers.</param>
    /// <param name="version">The release version.</param>
    /// <returns>The files of each installer.</returns>
    /// <exception cref="InvalidDataException">An installer differs from the build or from its archive.</exception>
    [SupportedOSPlatform("windows")]
    internal static async Task<List<(string Runtime, UiFile File)>> VerifyAsync(string archives, string input, string output, string version)
    {
        UiInstaller.ValidateInventory(input, version);
        UiInstaller.ValidateInventory(output, version);
        var installed = new List<(string Runtime, UiFile File)>();
        foreach (var runtime in UiInstaller.Runtimes)
        {
            var name = UiInstaller.GetName(version, runtime);
            var released = Path.Combine(output, name);
            if (!UiInstallerSignature.IsSignedVersionOf(await File.ReadAllBytesAsync(Path.Combine(input, name)), await File.ReadAllBytesAsync(released)))
            {
                throw new InvalidDataException($"'{name}' is not signed or changed after the build.");
            }

            var content = await UiInstallerContent.ReadAsync(released);
            var processor = runtime == "win-arm64" ? "Arm64" : "x64";
            if (content.ProductVersion != UiInstallerVersion.Map(version) || content.DisplayVersion != version
                || !content.Template.StartsWith($"{processor};", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"'{name}' has version {content.ProductVersion} ({content.DisplayVersion}) for {content.Template}.");
            }

            var files = UiArchive.Read(Path.Combine(archives, UiRelease.GetArchive(version, runtime)), runtime);
            content.RequireFiles(files, runtime);
            var folder = $"{UiRelease.GetFolder(runtime)}/";
            foreach (var file in files)
            {
                // The later checks use the bytes of the installer, not those of the archive.
                installed.Add((runtime, file with { Content = content.Files[file.Name[folder.Length..]] }));
            }
        }

        return installed;
    }
}
