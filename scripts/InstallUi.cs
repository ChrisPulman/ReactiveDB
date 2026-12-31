#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:property TargetFramework=net11.0-windows
#:property TargetFrameworks=
#:property EnableWindowsTargeting=true
#:property UseWPF=true
#:property PublishAot=false
#:property AllowUnsafeBlocks=true
#:project ../src/ReactiveDB/ReactiveDB.csproj
#:include ../apps/ReactiveDB.UI/Platform/MacBundle.cs

#:include DirectoryCleanup.cs
#:include UiArchive.cs
#:include UiAssociationEvidence.cs
#:include UiAssociationFixture.cs
#:include UiFile.cs
#:include UiFileUsers.cs
#:include UiInstallation.cs
#:include UiInstallationCheck.cs
#:include UiInstaller.cs
#:include UiRelease.cs
#:include UiShellOpenEvidence.cs
#:include UiWindowsAssociationProbe.cs

global using System.IO;

using ReactiveDB.Verification;

const int usageError = 2;

if (args is not [var runtime, var version, var older, var installer, var archive] || !UiInstaller.Runtimes.Contains(runtime) || !OperatingSystem.IsWindows())
{
    await Console.Error.WriteLineAsync("Usage on Windows: dotnet run --file scripts/InstallUi.cs -- <win-x64|win-arm64> <version> <older installer> <installer> <archive>");
    return usageError;
}

// It installs and removes the application of the current user, together with its settings.
if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true")
{
    await Console.Error.WriteLineAsync("""
        This script changes the computer, so it only runs in GitHub Actions.
        Use 'msiexec /a <installer> /qn TARGETDIR=<empty folder>' to look at the files of an installer.
        """);
    return usageError;
}

var check = new UiInstallationCheck(new UiInstallation(Path.GetFullPath(older), Path.GetFullPath(installer)), version, UiArchive.Read(archive, runtime), UiRelease.GetFolder(runtime));

await check.UpgradeRunningAsync();

await check.UpgradeUpdatedAsync();

await Console.Out.WriteLineAsync($"The installer for {runtime} passed.");

return 0;
