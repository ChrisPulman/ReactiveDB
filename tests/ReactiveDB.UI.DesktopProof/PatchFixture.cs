// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

var work = Path.GetFullPath("artifacts/update-desktop-proof");

var app = Path.Combine(work, "checkout/apps/ReactiveDB.UI");

const string State = "ReactiveDB.UI.Updates.FixtureTrust.State";

foreach (var file in Directory.EnumerateFiles(app, "*.cs", SearchOption.AllDirectories))
{
    if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
    {
        continue;
    }

    var text = File.ReadAllText(file);
    text = text.Replace("Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)", State, StringComparison.Ordinal)
        .Replace("Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create)", State, StringComparison.Ordinal)
        .Replace("Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify)", State, StringComparison.Ordinal)
        .Replace("        await PreferencesFeature.RegisterFilesAsync(view.Shell);\n", string.Empty, StringComparison.Ordinal);
    if (Path.GetFileName(file) == "App.cs")
    {
        text = text.Replace("using ReactiveDB.UI.Features;\n", string.Empty, StringComparison.Ordinal);
    }

    if (Path.GetFileName(file) == "ReleaseClient.cs")
    {
        text = text.Replace("https://api.github.com/repos/ChrisPulman/ReactiveDB/releases/latest", "http://127.0.0.1:38671/latest", StringComparison.Ordinal);
        var origin = text.IndexOf("        var validOrigin = ", StringComparison.Ordinal);
        var end = text.IndexOf("        if (!validOrigin", origin, StringComparison.Ordinal);
        text = $"{text[..origin]}{text[end..]}".Replace("if (!validOrigin || !validHost)", "if (!uri.IsLoopback || uri.Scheme != Uri.UriSchemeHttp)", StringComparison.Ordinal);
    }

    if (Path.GetFileName(file) == "ManifestTrust.cs")
    {
        text = text.Replace("Verify(manifest, signature, Publisher, Authority, null, TimeProvider.System.GetUtcNow());", "FixtureTrust.Verify(manifest, signature);", StringComparison.Ordinal);
        var constants = text.IndexOf("    /// <summary>Publisher identity", StringComparison.Ordinal);
        var constantsEnd = text.IndexOf("    /// <summary>Code signing", constants, StringComparison.Ordinal);
        text = $"{text[..constants]}{text[constantsEnd..]}";
    }

    if (Path.GetFileName(file) == "UpdateInstallation.cs")
    {
        var versionStart = text.IndexOf("        var version = ", StringComparison.Ordinal);
        var versionEnd = text.IndexOf(';', versionStart) + 1;
        text = $"{text[..versionStart]}        var version = FixtureTrust.Version;{text[versionEnd..]}";
        text = text.Replace("using System.Reflection;\n", string.Empty, StringComparison.Ordinal);
    }

    if (Path.GetFileName(file) == "Program.cs")
    {
        text = text.Replace(
            "        return handled ? 0",
            """
        if (!handled && File.Exists(Updates.FixtureTrust.FailurePath) && installation?.Version == "3.0.0")
        {
            return 0;
        }

        return handled ? 0
""",
            StringComparison.Ordinal);
    }

    File.WriteAllText(file, text);
}

var certificatePath = Path.Combine(work, "fixture-root.cer");

File.WriteAllText(Path.Combine(app, "Updates/FixtureTrust.cs"), $$"""
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace ReactiveDB.UI.Updates;

/// <summary>Isolated desktop proof trust, excluded from released source.</summary>
internal static class FixtureTrust
{
    /// <summary>Gets isolated writable state.</summary>
    internal static string State =>
        @"{{Path.Combine(work, "state")}}";

    /// <summary>Gets isolated startup failure marker.</summary>
    internal static string FailurePath =>
        @"{{Path.Combine(work, "fail-startup")}}";

    /// <summary>Gets the fixture version in application roots, falling back in helper cache.</summary>
    internal static string Version
    {
        get
        {
            var marker = Path.Combine(AppContext.BaseDirectory, "fixture-version");
            return File.Exists(marker) ? File.ReadAllText(marker).Trim() : "1.0.0";
        }
    }

    /// <summary>Checks the synthetic timestamped manifest.</summary>
    /// <param name="manifest">Manifest bytes.</param>
    /// <param name="signature">Signature bytes.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Verify(byte[] manifest, byte[] signature)
    {
        using var root = X509CertificateLoader.LoadCertificateFromFile(
            @"{{certificatePath}}");
        ManifestTrust.Verify(manifest, signature, "CN=Release Publisher", root.GetCertHashString(HashAlgorithmName.SHA256), new(root), TimeProvider.System.GetUtcNow());
    }
}

""");
