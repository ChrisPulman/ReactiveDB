#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:include ../apps/ReactiveDB.UI/Platform/MacBundle.cs

#:include UiArchive.cs
#:include UiFile.cs
#:include UiMacBundle.cs
#:include UiMacReport.cs
#:include UiMacSwitch.cs
#:include UiRelease.cs

using System.Security.Cryptography;
using ReactiveDB.Verification;

const int usageError = 2;

const int passwordLength = 32;

const string security = "security";

const string xcrun = "xcrun";

try
{
    switch (args)
    {
        case ["select"]:
        {
            await SelectAsync();
            break;
        }

        case ["sign", var version, var input, var work, var secrets]:
        {
            await SignAsync(version, input, work, Path.GetFullPath(secrets));
            break;
        }

        case ["notarise", var work, var secrets]:
        {
            await NotariseAsync(work, Path.GetFullPath(secrets));
            break;
        }

        default:
        {
            await Console.Error.WriteLineAsync("""
                Usage: dotnet run --file scripts/SignMacUi.cs -- <command>
                  select                                                 Chooses the kind of signature. The variables of the five Apple secrets contain true or false.
                  sign <version> <archive directory> <work> <secrets>    Extracts both bundles below <work> and signs them. <secrets> is a new temporary directory.
                  notarise <work> <secrets>                              Notarises the signed bundles and attaches the tickets.
                """);
            return usageError;
        }
    }
}
catch (Exception error) when (error is not OutOfMemoryException)
{
    await Console.Error.WriteLineAsync($"::error::{error.Message.ReplaceLineEndings("%0A")}");
    return 1;
}

return 0;

static string Required(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
    ? value
    : throw new InvalidOperationException($"Missing {name}.");

static async Task SelectAsync()
{
    var signature = UiMacSwitch.Select(Environment.GetEnvironmentVariable);
    await UiMacBundle.ReportAsync("GITHUB_OUTPUT", $"signature={signature}");
    await UiMacBundle.ReportAsync("GITHUB_STEP_SUMMARY", signature == UiMacSwitch.AdHoc
        ? """
            ### macOS signature: ad-hoc

            No Apple secrets exist, so the macOS application keeps its ad-hoc signature. Gatekeeper blocks downloaded copies until the user allows them.
            docs/Releases.md describes how to switch Apple signing on.
            """
        : """
            ### macOS signature: Developer ID

            All Apple secrets exist, so this job signs and notarises the macOS application.
            """);
    await Console.Out.WriteLineAsync($"macOS signature: {signature}");
}

static async Task SignAsync(string version, string input, string work, string secrets)
{
    var certificate = Convert.FromBase64String(Required("APPLE_CERTIFICATE_P12"));
    var password = Required("APPLE_CERTIFICATE_PASSWORD");
    CreatePrivateDirectory(secrets);
    var keychain = Path.Combine(secrets, "signing.keychain-db");
    var file = Path.Combine(secrets, "certificate.p12");
    var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(passwordLength));
    try
    {
        _ = await UiMacBundle.RunAsync(security, "create-keychain", "-p", key, keychain);
        _ = await UiMacBundle.RunAsync(security, "set-keychain-settings", "-lut", "3600", keychain);
        _ = await UiMacBundle.RunAsync(security, "unlock-keychain", "-p", key, keychain);
        await File.WriteAllBytesAsync(file, certificate);
        _ = await UiMacBundle.RunAsync(security, "import", file, "-k", keychain, "-f", "pkcs12", "-P", password, "-T", "/usr/bin/codesign");
        File.Delete(file);

        // Without this list, macOS would ask on the screen whether codesign may use the key.
        _ = await UiMacBundle.RunAsync(security, "set-key-partition-list", "-S", "apple-tool:,apple:", "-s", "-k", key, keychain);

        // codesign finds the intermediate certificate only in keychains of the search list.
        var (current, _) = await UiMacBundle.RunAsync(security, "list-keychains", "-d", "user");
        var others = Array.ConvertAll(current.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries), static line => line.Trim('"'));
        _ = await UiMacBundle.RunAsync(security, ["list-keychains", "-d", "user", "-s", keychain, .. others]);
        var (identities, _) = await UiMacBundle.RunAsync(security, "find-identity", "-v", "-p", "codesigning", keychain);
        var (fingerprint, team) = UiMacReport.FindIdentity(identities);
        foreach (var runtime in UiMacBundle.Runtimes)
        {
            var bundle = await UiMacBundle.ExtractAsync(Path.Combine(input, UiRelease.GetArchive(version, runtime)), runtime, Path.Combine(work, runtime));

            // The bundle signature covers the libraries, so it comes last. It also signs the main program.
            string[] targets = [.. UiMacBundle.FindCode(bundle)[..^1], bundle];
            foreach (var target in targets)
            {
                // There are deliberately no entitlements. docs/Releases.md gives the reason.
                _ = await UiMacBundle.RunAsync("codesign", "--force", "--options", "runtime", "--timestamp", "--keychain", keychain, "--sign", fingerprint, target);
                await Console.Out.WriteLineAsync($"Signed {target}");
            }
        }

        await UiMacBundle.ReportAsync("GITHUB_OUTPUT", $"team={team}");
    }
    finally
    {
        // Also removes the keychain from the search list. The workflow repeats this when the job is cancelled.
        try
        {
            if (File.Exists(keychain))
            {
                _ = await UiMacBundle.RunAsync(security, "delete-keychain", keychain);
            }
        }
        finally
        {
            Directory.Delete(secrets, recursive: true);
        }
    }
}

static async Task NotariseAsync(string work, string secrets)
{
    var content = Required("APPLE_API_KEY_P8");
    if (!PemEncoding.TryFind(content, out var fields) || content.AsSpan(fields.Label) is not "PRIVATE KEY")
    {
        throw new InvalidOperationException("APPLE_API_KEY_P8 must be the unchanged text of the AuthKey file.");
    }

    CreatePrivateDirectory(secrets);
    try
    {
        var key = Path.Combine(secrets, "key.p8");
        await File.WriteAllTextAsync(key, content);
        string[] account = ["--key", key, "--key-id", Required("APPLE_API_KEY_ID"), "--issuer", Required("APPLE_API_ISSUER_ID")];
        await Task.WhenAll(Array.ConvertAll(UiMacBundle.Runtimes, runtime => SubmitAsync(Path.Combine(work, runtime), account)));
    }
    finally
    {
        Directory.Delete(secrets, recursive: true);
    }
}

static async Task SubmitAsync(string directory, string[] account)
{
    var bundle = Path.Combine(directory, UiRelease.GetFolder(UiMacBundle.Runtimes[0]));
    var archive = Path.Combine(directory, "notarise.zip");
    _ = await UiMacBundle.RunAsync("ditto", "-c", "-k", "--keepParent", bundle, archive);
    var (answer, _) = await UiMacBundle.RunAsync(xcrun, ["notarytool", "submit", archive, .. account, "--wait", "--timeout", "60m", "--output-format", "json"]);

    // The exit code of a rejected submission is not documented, so the answer decides.
    var (id, accepted) = UiMacReport.ReadSubmission(answer);
    if (!accepted)
    {
        var (log, _) = await UiMacBundle.RunAsync(xcrun, ["notarytool", "log", id, .. account]);
        throw new InvalidOperationException($"Apple did not accept submission {id}.{Environment.NewLine}{answer}{Environment.NewLine}{log}");
    }

    _ = await UiMacBundle.RunAsync(xcrun, "stapler", "staple", bundle);
    await Console.Out.WriteLineAsync($"Notarised {bundle} as submission {id}");
}

static void CreatePrivateDirectory(string path)
{
    if (Path.Exists(path))
    {
        throw new IOException($"'{path}' already exists.");
    }

    _ = OperatingSystem.IsWindows()
        ? Directory.CreateDirectory(path)
        : Directory.CreateDirectory(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
}
