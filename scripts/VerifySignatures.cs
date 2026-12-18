#!/usr/bin/env dotnet
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#:package System.Security.Cryptography.Pkcs
#:include PortablePdbIdentity.cs
#:include ReleaseProvenance.cs

using System.Diagnostics;
using System.IO.Compression;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Xml.Linq;
using ReactiveDB.Verification;

const int expectedBinaries = 2;

var version = Required("VERSION");

var pin = Required("CERTUM_CERT_FINGERPRINT");

if (Convert.FromHexString(pin).Length != SHA256.HashSizeInBytes || Path.GetFileName(version) != version)
{
    throw new ArgumentException("Expected a SHA-256 certificate fingerprint and a release version.");
}

var prefix = Path.GetFullPath(Path.Combine("packages", $"ReactiveDB.{version}"));

// The unsigned artifact comes from the build job, which validated its metadata before signing.
var unsignedPrefix = Path.GetFullPath(Path.Combine("unsigned-packages", $"ReactiveDB.{version}"));

ReleaseProvenance.Verify(unsignedPrefix, prefix);

var report = Run("dotnet", "nuget", "verify", $"{prefix}.nupkg", "--all", "--certificate-fingerprint", pin, "--force-english-output");

if (report.Contains("NU3027", StringComparison.OrdinalIgnoreCase))
{
    throw new InvalidDataException("The package signature requires a timestamp.");
}

using var package = ZipFile.OpenRead($"{prefix}.nupkg");

using var symbols = ZipFile.OpenRead($"{prefix}.snupkg");

using var manifest = package.GetEntry("ReactiveDB.nuspec")?.Open() ?? throw new InvalidDataException("Missing package metadata.");

var root = XElement.Load(manifest);

var ns = root.Name.Namespace;

var metadata = root.Element(ns + "metadata");

if (root.Name.LocalName != "package" || metadata?.Element(ns + "id")?.Value != "ReactiveDB"
    || metadata.Element(ns + "version")?.Value != version)
{
    throw new InvalidDataException("Unexpected package identity or version.");
}

var binaries = 0;

foreach (var entry in package.Entries)
{
    if (entry.FullName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
        || entry.FullName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
    {
        binaries++;
    }
}

if (binaries != expectedBinaries)
{
    throw new InvalidDataException("Expected exactly two package binaries.");
}

var sdk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Windows Kits", "10", "bin");

string? signTool = null;

Version? latest = null;

foreach (var path in Directory.EnumerateDirectories(sdk))
{
    var candidate = Path.Combine(path, "x64", "signtool.exe");
    if (!Version.TryParse(Path.GetFileName(path), out var current) || current <= latest || !File.Exists(candidate))
    {
        continue;
    }

    latest = current;
    signTool = candidate;
}

if (signTool is null)
{
    throw new FileNotFoundException("Install Windows SDK SignTool.");
}

var temp = Directory.CreateTempSubdirectory("ReactiveDB-");

try
{
    foreach (var framework in new[] { "net10.0", "net11.0" })
    {
        var library = package.GetEntry($"lib/{framework}/ReactiveDB.dll");
        var symbol = symbols.GetEntry($"lib/{framework}/ReactiveDB.pdb");
        if (library is null || symbol is not { Length: > 0 })
        {
            throw new InvalidDataException($"Missing library or symbols for {framework}.");
        }

        var path = Path.Combine(temp.FullName, $"ReactiveDB.{framework}.dll");
        var symbolPath = Path.ChangeExtension(path, ".pdb");
        library.ExtractToFile(path);
        symbol.ExtractToFile(symbolPath);

        // /tw reports missing timestamps as warnings. Treat warnings (exit code 2) as failures.
        _ = Run(signTool, "verify", "/pa", "/tw", path);
        using var stream = File.OpenRead(path);
        using var pe = new PEReader(stream);
        var directory = pe.PEHeaders.PEHeader!.CertificateTableDirectory;
        stream.Position = directory.RelativeVirtualAddress;
        using var reader = new BinaryReader(stream);
        var length = reader.ReadInt32();
        const int headerSize = 8;
        const int revision = 0x200;
        const int pkcsSignedData = 2;
        if (length <= headerSize || length > directory.Size || reader.ReadUInt16() != revision || reader.ReadUInt16() != pkcsSignedData)
        {
            throw new InvalidDataException("Expected an embedded Authenticode signature.");
        }

        var cms = new SignedCms();
        cms.Decode(reader.ReadBytes(length - headerSize));
        if (cms.SignerInfos.Count != 1)
        {
            throw new CryptographicException("Expected one assembly signer.");
        }

        using var signer = cms.SignerInfos[0].Certificate ?? throw new CryptographicException("Missing signer.");
        if (!CryptographicOperations.FixedTimeEquals(signer.GetCertHash(HashAlgorithmName.SHA256), Convert.FromHexString(pin)))
        {
            throw new CryptographicException($"Unexpected signer for {framework}.");
        }

        using var symbolStream = File.OpenRead(symbolPath);
        if (!PortablePdbIdentity.Matches(pe, symbolStream))
        {
            throw new InvalidDataException($"The portable symbols do not match the assembly for {framework}.");
        }
    }
}
finally
{
    temp.Delete(recursive: true);
}

if (Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY") is { Length: > 0 } summaryPath)
{
    File.AppendAllText(summaryPath, $"""
        ### Verified release artifact SHA-256

        | Artifact | SHA-256 |
        | --- | --- |
        | `{Path.GetFileName(prefix)}.nupkg` | `{HashFile($"{prefix}.nupkg")}` |
        | `{Path.GetFileName(prefix)}.snupkg` | `{HashFile($"{prefix}.snupkg")}` |
        | Validated unsigned `{Path.GetFileName(unsignedPrefix)}.nupkg` | `{HashFile($"{unsignedPrefix}.nupkg")}` |

        """);
}

static string HashFile(string path)
{
    using var stream = File.OpenRead(path);
    return Convert.ToHexString(SHA256.HashData(stream));
}

static string Required(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
    ? value
    : throw new InvalidOperationException($"Missing {name}.");

static string Run(string file, params string[] arguments)
{
    var start = new ProcessStartInfo(file) { RedirectStandardOutput = true, RedirectStandardError = true };
    foreach (var argument in arguments)
    {
        start.ArgumentList.Add(argument);
    }

    using var process = Process.Start(start) ?? throw new InvalidOperationException($"Cannot launch {file}.");
    var output = process.StandardOutput.ReadToEndAsync();
    var error = process.StandardError.ReadToEndAsync();
    var status = process.WaitForExitStatus();
    Task.WaitAll(output, error);
    var report = output.Result + Environment.NewLine + error.Result;
    if (status.ExitCode != 0)
    {
        throw new InvalidOperationException($"{file} returned {status.ExitCode}.{Environment.NewLine}{report}");
    }

    return report;
}
