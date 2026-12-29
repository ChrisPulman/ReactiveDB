// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Security;
using System.Security.Cryptography;
using System.Text;

namespace ReactiveDB.Verification;

/// <summary>Builds a Windows installer with exactly the files of an application archive.</summary>
internal static class UiInstallerBuilder
{
    /// <summary>The identifier of the installation folder in <c>Package.wxs</c>.</summary>
    private const string InstallFolder = "INSTALLFOLDER";

    /// <summary>The namespace of the component identifiers. Windows Installer needs the same identifier for the same path in every version.</summary>
    private static readonly Guid Components = new("2f0ec6f8-2bc4-4029-9fd9-4f438fff5301");

    /// <summary>Characters that Windows does not allow or that Windows Installer replaces.</summary>
    private static readonly SearchValues<char> Unsupported = SearchValues.Create("[]{}<>:\"|?*;");

    /// <summary>Builds an installer.</summary>
    /// <param name="files">The files of the archive.</param>
    /// <param name="version">The release version.</param>
    /// <param name="runtime">The runtime identifier.</param>
    /// <param name="output">The directory for the installer.</param>
    /// <returns>The installer.</returns>
    /// <exception cref="ArgumentException">The version cannot be ordered.</exception>
    /// <exception cref="InvalidDataException">Windows Installer cannot store a file name.</exception>
    /// <exception cref="IOException">The installer exists.</exception>
    /// <exception cref="InvalidOperationException">WiX reports an error or a warning.</exception>
    internal static async Task<string> BuildAsync(List<UiFile> files, string version, string runtime, string output)
    {
        var product = UiInstallerVersion.Map(version);
        var target = Path.Combine(Directory.CreateDirectory(output).FullName, UiInstaller.GetName(version, runtime));
        if (Path.Exists(target))
        {
            throw new IOException($"'{target}' already exists.");
        }

        var work = Directory.CreateTempSubdirectory("reactivedb-ui-installer-");
        try
        {
            var list = Path.Combine(work.FullName, "Files.wxs");
            await File.WriteAllTextAsync(list, await WriteFilesAsync(files, runtime, work).ConfigureAwait(false)).ConfigureAwait(false);
            var bytes = 0L;
            foreach (var file in files)
            {
                bytes += file.Content.Length;
            }

            const int kilobyte = 1024;
            _ = await ReleaseSignatures.RunAsync(
                "dotnet",
                null,
                "build",
                GetProject(),
                "-c",
                "Release",
                "--nologo",
                "-warnaserror",
                $"-p:Platform={runtime[(runtime.IndexOf('-', StringComparison.Ordinal) + 1)..]}",
                $"-p:InstallerName={Path.GetFileNameWithoutExtension(target)}",
                $"-p:ProductVersion={product}",
                $"-p:DisplayVersion={version}",
                $"-p:InstalledSize={(bytes / kilobyte).ToString(CultureInfo.InvariantCulture)}",
                $"-p:FileList={list}",
                $"-p:BaseIntermediateOutputPath={Path.Combine(work.FullName, "obj")}/",
                "-o",
                Path.Combine(work.FullName, "out")).ConfigureAwait(false);
            File.Move(Path.Combine(work.FullName, "out", Path.GetFileName(target)), target);
            return target;
        }
        finally
        {
            await DirectoryCleanup.DeleteAsync(work).ConfigureAwait(false);
        }
    }

    /// <summary>Extracts the files and describes each as a component of its own.</summary>
    /// <param name="files">The files of the archive.</param>
    /// <param name="runtime">The runtime identifier.</param>
    /// <param name="work">The working directory.</param>
    /// <returns>The WiX source.</returns>
    /// <exception cref="InvalidDataException">Windows Installer cannot store a file name.</exception>
    private static async Task<string> WriteFilesAsync(List<UiFile> files, string runtime, DirectoryInfo work)
    {
        var folder = $"{UiRelease.GetFolder(runtime)}/";
        var program = UiRelease.GetExecutable(runtime);
        var folders = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var components = new StringBuilder();
        for (var index = 0; index < files.Count; index++)
        {
            var file = files[index];
            var name = file.Name[folder.Length..].Replace('/', '\\');
            if (name.AsSpan().ContainsAny(Unsupported))
            {
                throw new InvalidDataException($"The Windows installer cannot contain '{file.Name}'.");
            }

            // The names come from an archive, so they are never used as paths.
            var source = Path.Combine(work.FullName, $"{index}.bin");
            await File.WriteAllBytesAsync(source, file.Content).ConfigureAwait(false);
            for (var end = name.IndexOf('\\', StringComparison.Ordinal); end >= 0; end = name.IndexOf('\\', end + 1))
            {
                _ = folders.TryAdd(name[..end].ToUpperInvariant(), name[..end]);
            }

            var separator = name.LastIndexOf('\\');
            var parent = separator < 0 ? InstallFolder : GetIdentifier('D', name[..separator]);
            var id = file.Name == program ? Path.GetFileName(program) : GetIdentifier('F', name);

            // Windows Installer replaces a companion file together with the program, whatever its own version is. Some libraries have no complete version.
            var companion = file.Name == program ? string.Empty : $"CompanionFile=\"{Path.GetFileName(program)}\" ";
            _ = components.AppendLine($"""
                <Component Id="{GetIdentifier('C', name)}" Guid="{CreateGuid(name)}" Directory="{parent}">
                  {GetKeyPath(name)}
                  <File Id="{id}" Name="{SecurityElement.Escape(name[(separator + 1)..])}" Source="{SecurityElement.Escape(source)}" {companion}/>
                </Component>
                """);
        }

        var directories = new StringBuilder();
        foreach (var path in folders.Values)
        {
            var separator = path.LastIndexOf('\\');
            var parent = separator < 0 ? InstallFolder : GetIdentifier('D', path[..separator]);
            var id = GetIdentifier('D', path);
            _ = directories.AppendLine($"""
                <DirectoryRef Id="{parent}"><Directory Id="{id}" Name="{SecurityElement.Escape(path[(separator + 1)..])}" /></DirectoryRef>
                """);

            // Windows Installer only removes a folder when a component asks for it.
            _ = components.AppendLine($"""
                <Component Id="{GetIdentifier('C', $"{path}\\")}" Guid="{CreateGuid($"{path}\\")}" Directory="{id}">
                  {GetKeyPath($"{path}\\")}
                  <RemoveFolder Id="{GetIdentifier('R', path)}" On="uninstall" />
                </Component>
                """);
        }

        return $"""
            <Wix xmlns="http://wixtoolset.org/schemas/v4/wxs">
              <Fragment>
            {directories}
                <ComponentGroup Id="ApplicationFiles">
            {components}
                </ComponentGroup>
              </Fragment>
            </Wix>
            """;
    }

    /// <summary>Creates the registry value that identifies a component. Unlike a file, it does not keep Windows Installer from replacing a newer version. The application reads the names.</summary>
    /// <param name="name">The relative path, which ends with a separator for a folder. The registry gets it with the separators of the archive, and the application converts them.</param>
    /// <returns>The WiX element.</returns>
    private static string GetKeyPath(string name) =>
        $"""<RegistryValue Root="HKMU" Key="{UiInstaller.FilesKey}" Name="{SecurityElement.Escape(name.Replace('\\', '/'))}" Type="string" Value="1" KeyPath="yes" />""";

    /// <summary>Creates an identifier that every path can have.</summary>
    /// <param name="kind">The first letter.</param>
    /// <param name="name">The relative path.</param>
    /// <returns>The identifier.</returns>
    private static string GetIdentifier(char kind, string name) => $"{kind}{CreateGuid(name):N}";

    /// <summary>Creates the stable identifier of a path like UUID version 8.</summary>
    /// <param name="name">The relative path.</param>
    /// <returns>The identifier.</returns>
    private static Guid CreateGuid(string name)
    {
        const int length = 16;
        const int versionByte = 6;
        const int variantByte = 8;
        var hash = SHA256.HashData([.. Components.ToByteArray(bigEndian: true), .. Encoding.UTF8.GetBytes(name.ToUpperInvariant())]).AsSpan(0, length);
        hash[versionByte] = (byte)((hash[versionByte] & 0x0F) | 0x80);
        hash[variantByte] = (byte)((hash[variantByte] & 0x3F) | 0x80);
        return new(hash, bigEndian: true);
    }

    /// <summary>Finds the project of the installer.</summary>
    /// <param name="source">The path of this file.</param>
    /// <returns>The project.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static string GetProject([CallerFilePath] string source = "") =>
        Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(source)!)!, "installer", "ReactiveDB.UI.Installer.wixproj");
}
