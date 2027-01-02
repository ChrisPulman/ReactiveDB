#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:include ../apps/ReactiveDB.UI/Platform/MacBundle.cs

#:include DirectoryCleanup.cs
#:include UiNotices.cs

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using ReactiveDB.UI.Platform;

const string Usage = """
    Usage: dotnet run --file scripts/PackageUi.cs -- <rid> <output-directory> [version] [--published <directory>]
      <rid>        A Windows, Linux or macOS runtime identifier, such as linux-x64, win-arm64 or osx-arm64.
      [version]    A semantic version. The default comes from the repository tags, and 0.0.0 in the macOS bundle.
      --published  Lays out an existing publish directory instead of running dotnet publish.
    """;

const string PublishedOption = "--published";

const string ExecutableName = "ReactiveDB.UI";

const string DefaultVersion = "0.0.0";

const int UsageError = 2;

const string DocumentTypes = $"""
      <key>CFBundleDocumentTypes</key>
      <array>
        <dict>
          <key>CFBundleTypeName</key>
          <string>ReactiveDB database</string>
          <key>CFBundleTypeRole</key>
          <string>Editor</string>
          <key>CFBundleTypeIconFile</key>
          <string>ReactiveDB-file.icns</string>
          <key>LSHandlerRank</key>
          <string>Owner</string>
          <key>LSItemContentTypes</key>
          <array>
            <string>{MacBundle.ContentType}</string>
          </array>
        </dict>
      </array>
      <key>UTExportedTypeDeclarations</key>
      <array>
        <dict>
          <key>UTTypeIdentifier</key>
          <string>{MacBundle.ContentType}</string>
          <key>UTTypeDescription</key>
          <string>ReactiveDB database</string>
          <key>UTTypeIconFile</key>
          <string>ReactiveDB-file.icns</string>
          <key>UTTypeConformsTo</key>
          <array>
            <string>public.data</string>
          </array>
          <key>UTTypeTagSpecification</key>
          <dict>
            <key>public.filename-extension</key>
            <array>
              <string>dbrx</string>
            </array>
            <key>public.mime-type</key>
            <array>
              <string>application/x-reactivedb</string>
            </array>
          </dict>
        </dict>
      </array>
    """;

string? published = null;

var values = args;

if (args is [.. var leading, PublishedOption, var directory])
{
    values = leading;
    published = Path.GetFullPath(directory);
}

if (values is not [var runtime, var outputDirectory, .. var remaining]
    || remaining.Length > 1
    || !RuntimePattern().IsMatch(runtime)
    || (remaining is [var requested] && !VersionPattern().IsMatch(requested)))
{
    await Console.Error.WriteLineAsync(Usage);
    return UsageError;
}

var version = remaining is [var specified] ? specified : null;

var isMac = runtime.StartsWith("osx-", StringComparison.Ordinal);

var repository = GetRepository();

var destination = Path.Combine(Path.GetFullPath(outputDirectory), isMac ? MacBundle.Name : "ReactiveDB");

if (Path.Exists(destination))
{
    await Console.Error.WriteLineAsync($"{destination} already exists. Delete it or choose another output directory.");
    return 1;
}

var temporary = published is null ? Directory.CreateTempSubdirectory("reactivedb-ui-") : null;

try
{
    var source = published ?? temporary!.FullName;
    if (published is null)
    {
        await PublishAsync(source);
    }

    var executable = runtime.StartsWith("win-", StringComparison.Ordinal) ? $"{ExecutableName}.exe" : ExecutableName;
    if (!File.Exists(Path.Combine(source, executable)))
    {
        throw new InvalidOperationException($"The publish directory does not contain {executable}.");
    }

    var contents = Path.Combine(destination, "Contents");
    var code = isMac ? Path.Combine(contents, "MacOS") : destination;
    var notices = ReactiveDB.Verification.UiNotices.Create(repository, runtime);
    CopyRuntimeFiles(source, code);
    MakeExecutable(Path.Combine(code, executable));
    if (isMac)
    {
        await CompleteBundleAsync(contents);
    }

    var resources = isMac ? Path.Combine(contents, "Resources") : destination;
    File.Copy(Path.Combine(repository, "LICENSE"), Path.Combine(resources, "LICENSE"));
    await File.WriteAllTextAsync(Path.Combine(resources, "THIRD-PARTY-NOTICES.txt"), notices);
}
finally
{
    if (temporary is not null)
    {
        await ReactiveDB.Verification.DirectoryCleanup.DeleteAsync(temporary);
    }
}

await Console.Out.WriteLineAsync($"Created {destination}");

await Console.Out.WriteLineAsync(isMac
    ? "The bundle is not signed with a developer certificate or notarised. Gatekeeper blocks downloaded copies until you sign and notarise it."
    : "This copy is not signed. The release workflow signs the Windows files and the manifest of all archives.");

return 0;

async Task PublishAsync(string output)
{
    var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, WorkingDirectory = repository };
    foreach (var argument in (string[])["publish", Path.Combine("apps", ExecutableName), "-c", "Release", "-f", "net11.0", "-r", runtime, "-o", output])
    {
        start.ArgumentList.Add(argument);
    }

    if (version is not null)
    {
        start.ArgumentList.Add($"-p:MinVerVersionOverride={version}");
    }

    using var process = Process.Start(start) ?? throw new InvalidOperationException("Cannot start dotnet publish.");
#if NET11_0_OR_GREATER
    var status = await process.WaitForExitStatusAsync();
    var succeeded = status is { ExitCode: 0, Signal: null, Canceled: false };
#else
    await process.WaitForExitAsync();
    var succeeded = process.ExitCode == 0;
#endif
    if (!succeeded)
    {
        throw new InvalidOperationException("dotnet publish failed.");
    }
}

async Task CompleteBundleAsync(string contents)
{
    var resources = Path.Combine(contents, "Resources");
    _ = Directory.CreateDirectory(resources);
    foreach (var icon in (string[])["ReactiveDB.icns", "ReactiveDB-file.icns"])
    {
        File.Copy(Path.Combine(repository, "branding", icon), Path.Combine(resources, icon));
    }

    // Bundle versions allow only numbers, so prerelease and build labels are dropped.
    var number = (version ?? DefaultVersion).Split('-', '+')[0];
    await File.WriteAllTextAsync(Path.Combine(contents, "Info.plist"), CreateInformation(number));
}

static void CopyRuntimeFiles(string source, string target)
{
    foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
    {
        var relative = Path.GetRelativePath(source, file);

        // Debug symbols and API documentation are not used at run time.
        if (Path.GetExtension(file) is ".dbg" or ".pdb" or ".xml" || relative.Contains(".dSYM", StringComparison.OrdinalIgnoreCase))
        {
            continue;
        }

        var copy = Path.Combine(target, relative);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
        File.Copy(file, copy);
    }
}

static void MakeExecutable(string path)
{
    if (OperatingSystem.IsWindows())
    {
        return;
    }

    File.SetUnixFileMode(
        path,
        File.GetUnixFileMode(path) | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute);
}

static string CreateInformation(string number) => $"""
    <?xml version="1.0" encoding="UTF-8"?>
    <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
    <plist version="1.0">
    <dict>
      <key>CFBundleInfoDictionaryVersion</key>
      <string>6.0</string>
      <key>CFBundlePackageType</key>
      <string>APPL</string>
      <key>CFBundleIdentifier</key>
      <string>{MacBundle.Identifier}</string>
      <key>CFBundleName</key>
      <string>ReactiveDB</string>
      <key>CFBundleDisplayName</key>
      <string>ReactiveDB</string>
      <key>CFBundleExecutable</key>
      <string>{ExecutableName}</string>
      <key>CFBundleIconFile</key>
      <string>ReactiveDB.icns</string>
      <key>CFBundleShortVersionString</key>
      <string>{number}</string>
      <key>CFBundleVersion</key>
      <string>{number}</string>
      <key>LSApplicationCategoryType</key>
      <string>public.app-category.developer-tools</string>
      <key>NSHighResolutionCapable</key>
      <true/>
      <key>NSLocalNetworkUsageDescription</key>
      <string>ReactiveDB connects to database servers and shared databases in your network.</string>
      <key>NSPrincipalClass</key>
      <string>NSApplication</string>
    {DocumentTypes}
    </dict>
    </plist>

    """;

static string GetRepository([CallerFilePath] string source = "") => Path.GetDirectoryName(Path.GetDirectoryName(source)!)!;

/// <summary>Holds the generated argument patterns.</summary>
internal static partial class Program
{
    /// <summary>Matches supported desktop runtime identifiers.</summary>
    /// <returns>The compiled pattern.</returns>
    [GeneratedRegex(@"\A(win|linux|linux-musl|osx)-(x64|x86|arm64|arm)\z", RegexOptions.CultureInvariant)]
    private static partial Regex RuntimePattern();

    /// <summary>Matches semantic versions.</summary>
    /// <returns>The compiled pattern.</returns>
    [GeneratedRegex(@"\A[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?(\+[0-9A-Za-z.-]+)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex VersionPattern();
}
