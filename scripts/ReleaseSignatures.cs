// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Formats.Asn1;
using System.IO.Compression;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Xml.Linq;

namespace ReactiveDB.Verification;

/// <summary>Verifies NuGet and Authenticode signatures and identifies their signed payloads.</summary>
internal static class ReleaseSignatures
{
    /// <summary>The canonical NuGet.org v3 service index.</summary>
    internal const string NuGetServiceIndex = "https://api.nuget.org/v3/index.json";

    /// <summary>The signed CAdES commitment-type attribute.</summary>
    private const string CommitmentType = "1.2.840.113549.1.9.16.2.16";

    /// <summary>The NuGet author signature commitment.</summary>
    private const string ProofOfOrigin = "1.2.840.113549.1.9.16.6.1";

    /// <summary>The NuGet repository signature commitment.</summary>
    private const string ProofOfReceipt = "1.2.840.113549.1.9.16.6.2";

    /// <summary>The signed NuGet repository service index attribute.</summary>
    private const string RepositoryServiceIndex = "1.3.6.1.4.1.311.84.2.1.1.1";

    /// <summary>The NuGet RFC 3161 timestamp attribute.</summary>
    private const string SignatureTimestamp = "1.2.840.113549.1.9.16.2.14";

    /// <summary>The Authenticode RFC 3161 timestamp attribute.</summary>
    private const string AuthenticodeTimestamp = "1.3.6.1.4.1.311.3.3.1";

    /// <summary>Verifies a package's author and, for published packages, its repository countersignature.</summary>
    /// <param name="path">Path to the complete NuGet package.</param>
    /// <param name="authorPin">SHA-256 fingerprint of the author certificate.</param>
    /// <param name="repositoryPin">SHA-256 fingerprint of the NuGet.org certificate, or null before publication.</param>
    /// <returns>A task that completes after signature verification.</returns>
    /// <exception cref="InvalidDataException">The package has no signature or NuGet reported signature warnings.</exception>
    /// <exception cref="CryptographicException">The signature roles or certificates are not as expected.</exception>
    internal static async Task VerifyPackageAsync(string path, string authorPin, string? repositoryPin = null)
    {
        var arguments = new List<string> { "nuget", "verify", path, "--all", "--certificate-fingerprint", authorPin, "--force-english-output" };
        if (repositoryPin is not null)
        {
            arguments.AddRange(["--certificate-fingerprint", repositoryPin]);
        }

        var report = await RunAsync("dotnet", null, [.. arguments]);
        if (report.Contains("NU3027", StringComparison.OrdinalIgnoreCase)
            || report.Contains("warn :", StringComparison.OrdinalIgnoreCase)
            || report.Contains("warning NU3", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"NuGet signature verification reported warnings.{Environment.NewLine}{report}");
        }

        await using var archive = await ZipFile.OpenReadAsync(path);
        var entry = archive.GetEntry(ReleaseProvenance.SignatureEntry)
            ?? throw new InvalidDataException("Missing package signature.");
        await using var signature = await entry.OpenAsync();
        await using var data = new MemoryStream();
        await signature.CopyToAsync(data);
        var cms = new SignedCms();
        cms.Decode(data.ToArray());
        var author = GetSingleSigner(cms);
        VerifyCommitment(author, ProofOfOrigin);
        await Console.Out.WriteLineAsync(VerifySigner(author, authorPin, SignatureTimestamp, "NuGet author"));

        if (repositoryPin is null)
        {
            return;
        }

        if (author.CounterSignerInfos.Count != 1)
        {
            throw new CryptographicException("Expected one NuGet.org repository countersignature.");
        }

        var repository = author.CounterSignerInfos[0];
        VerifyCommitment(repository, ProofOfReceipt);
        var service = new AsnReader(ReadAttribute(repository.SignedAttributes, RepositoryServiceIndex), AsnEncodingRules.DER);
        if (service.ReadCharacterString(UniversalTagNumber.IA5String) != NuGetServiceIndex)
        {
            throw new CryptographicException("Unexpected NuGet repository service index.");
        }

        service.ThrowIfNotEmpty();
        await Console.Out.WriteLineAsync(VerifySigner(repository, repositoryPin, SignatureTimestamp, "NuGet.org repository"));
    }

    /// <summary>Verifies the packaged assemblies and matches their portable PDBs.</summary>
    /// <param name="prefix">Full path to the artifact pair without file extensions.</param>
    /// <param name="version">Expected ReactiveDB version.</param>
    /// <param name="pin">SHA-256 fingerprint of the assembly signing certificate.</param>
    /// <returns>A task that completes after both frameworks' binaries and symbols are verified.</returns>
    /// <exception cref="InvalidDataException">A binary or symbol file is missing or does not match.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task VerifyBinariesAndSymbolsAsync(string prefix, string version, string pin) =>
        VerifyBinariesAndSymbolsAsync(prefix, version, pin, "ReactiveDB");

    /// <summary>Verifies assemblies and portable symbols for the specified package identity.</summary>
    /// <param name="prefix">Artifact pair path without extensions.</param>
    /// <param name="version">Expected package version.</param>
    /// <param name="pin">Expected signing certificate fingerprint.</param>
    /// <param name="packageId">Expected package and assembly identity.</param>
    /// <returns>The verification task.</returns>
    /// <exception cref="InvalidDataException">A library or its matching symbols are invalid.</exception>
    internal static async Task VerifyBinariesAndSymbolsAsync(string prefix, string version, string pin, string packageId)
    {
        await using var package = await ZipFile.OpenReadAsync($"{prefix}.nupkg");
        await using var symbols = await ZipFile.OpenReadAsync($"{prefix}.snupkg");
        await VerifyPackageIdentityAsync(package, version, packageId);
        await VerifyPackageIdentityAsync(symbols, version, packageId);
        VerifyBinaryCount(package);
        var signTool = FindSignTool();
        var temp = Directory.CreateTempSubdirectory("ReactiveDB-signatures-");
        try
        {
            foreach (var framework in new[] { "net10.0", "net11.0" })
            {
                var library = package.GetEntry($"lib/{framework}/{packageId}.dll");
                var symbol = symbols.GetEntry($"lib/{framework}/{packageId}.pdb");
                if (library is not { Length: > 0 } || symbol is not { Length: > 0 })
                {
                    throw new InvalidDataException($"Missing library or symbols for {framework}.");
                }

                var path = Path.Combine(temp.FullName, $"{packageId}.{framework}.dll");
                var symbolPath = Path.ChangeExtension(path, ".pdb");
                await library.ExtractToFileAsync(path);
                await symbol.ExtractToFileAsync(symbolPath);

                await VerifyAuthenticodeAsync(signTool, path);
                await using var stream = File.OpenRead(path);
                using var pe = new PEReader(stream);
                var cms = ReadAuthenticode(pe, stream);
                await Console.Out.WriteLineAsync(VerifySigner(GetSingleSigner(cms), pin, AuthenticodeTimestamp, $"Authenticode {framework}"));

                await using var symbolStream = File.OpenRead(symbolPath);
                if (!PortablePdbIdentity.Matches(pe, symbolStream))
                {
                    throw new InvalidDataException($"The portable symbols do not match the assembly for {framework}.");
                }

                await Console.Out.WriteLineAsync($"Matched {symbol.FullName}; SHA-256 {HashFile(symbolPath)}.");
            }
        }
        finally
        {
            await DirectoryCleanup.DeleteAsync(temp);
        }
    }

    /// <summary>Verifies the Authenticode signature of one program or library with SignTool.</summary>
    /// <param name="path">Path to the signed image.</param>
    /// <param name="pin">SHA-256 fingerprint of the signing certificate, or null for a file that another publisher signed.</param>
    /// <param name="label">The name for the evidence.</param>
    /// <returns>The verified identity for the evidence.</returns>
    internal static async Task<string> VerifyImageAsync(string path, string? pin, string label)
    {
        await VerifyAuthenticodeAsync(FindSignTool(), path);
        await using var stream = File.OpenRead(path);
        using var pe = new PEReader(stream);
        var signer = GetSingleSigner(ReadAuthenticode(pe, stream));
        return pin is null
            ? $"{label}: kept the trusted and timestamped signature of {signer.Certificate?.Subject}."
            : VerifySigner(signer, pin, AuthenticodeTimestamp, label);
    }

    /// <summary>Requires a trusted and timestamped Authenticode signature of a file that is no program, such as an installer.</summary>
    /// <param name="path">The file.</param>
    /// <returns>A task that completes after the check.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Task VerifyFileAsync(string path) => VerifyAuthenticodeAsync(FindSignTool(), path);

    /// <summary>Returns the SHA-256 of a file in uppercase hexadecimal.</summary>
    /// <param name="path">Path to the file to hash.</param>
    /// <returns>The uppercase SHA-256 digest.</returns>
    internal static string HashFile(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    /// <summary>Runs a release tool, returning its output only if it exits successfully.</summary>
    /// <param name="file">The executable to launch.</param>
    /// <param name="workingDirectory">The working directory, or null to inherit it.</param>
    /// <param name="arguments">The executable arguments, passed without shell expansion.</param>
    /// <returns>The tool's output.</returns>
    /// <exception cref="InvalidOperationException">The process did not start or did not succeed.</exception>
    internal static async Task<string> RunAsync(string file, string? workingDirectory, params string[] arguments)
    {
        var start = new ProcessStartInfo(file) { RedirectStandardOutput = true, RedirectStandardError = true };
        if (workingDirectory is not null)
        {
            start.WorkingDirectory = workingDirectory;
        }

        start.Environment["MSBUILDDISABLENODEREUSE"] = "1";
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException($"Cannot launch {file}.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
#if NET11_0_OR_GREATER
        var status = await process.WaitForExitStatusAsync();
        var succeeded = status is { ExitCode: 0, Signal: null, Canceled: false };
#else
        await process.WaitForExitAsync();
        var status = process.ExitCode;
        var succeeded = status == 0;
#endif
        var report = await output + Environment.NewLine + await error;
        if (!succeeded)
        {
            throw new InvalidOperationException($"{file} returned {status}.{Environment.NewLine}{report}");
        }

        return report;
    }

    /// <summary>Requires trusted and timestamped Authenticode signatures.</summary>
    /// <param name="signTool">Path to SignTool.</param>
    /// <param name="path">Path to the signed image.</param>
    /// <returns>A task that completes after verification.</returns>
    /// <remarks><c>/tw</c> reports missing timestamps as warnings with exit code 2, which also fail the tool run.</remarks>
    private static async Task VerifyAuthenticodeAsync(string signTool, string path) =>
        _ = await RunAsync(signTool, null, "verify", "/pa", "/all", "/tw", path);

    /// <summary>Checks the ReactiveDB package identity and version.</summary>
    /// <param name="package">The library package.</param>
    /// <param name="version">The expected package version.</param>
    /// <param name="packageId">The expected package identity.</param>
    /// <returns>A task that completes after validation.</returns>
    /// <exception cref="InvalidDataException">The manifest is missing or not as expected.</exception>
    private static async Task VerifyPackageIdentityAsync(ZipArchive package, string version, string packageId)
    {
        var entry = package.GetEntry($"{packageId}.nuspec") ?? throw new InvalidDataException("Missing package metadata.");
        await using var manifest = await entry.OpenAsync();
        var root = await XElement.LoadAsync(manifest, LoadOptions.None, CancellationToken.None);
        var ns = root.Name.Namespace;
        var metadata = root.Element(ns + "metadata");
        if (root.Name.LocalName != "package" || metadata?.Element(ns + "id")?.Value != packageId
            || metadata.Element(ns + "version")?.Value != version)
        {
            throw new InvalidDataException("Unexpected package identity or version.");
        }
    }

    /// <summary>Checks that the package has exactly two binary assets.</summary>
    /// <param name="package">The library package.</param>
    /// <exception cref="InvalidDataException">The package contains the wrong number of binaries.</exception>
    private static void VerifyBinaryCount(ZipArchive package)
    {
        const int expectedBinaries = 2;
        var binaries = 0;
        foreach (var asset in package.Entries)
        {
            if (asset.FullName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                || asset.FullName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                binaries++;
            }
        }

        if (binaries != expectedBinaries)
        {
            throw new InvalidDataException("Expected exactly two package binaries.");
        }
    }

    /// <summary>Finds the latest installed x64 Windows SDK SignTool.</summary>
    /// <returns>The full path to SignTool.</returns>
    /// <exception cref="FileNotFoundException">The Windows SDK SignTool was not installed.</exception>
    private static string FindSignTool()
    {
        var sdk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Windows Kits", "10", "bin");
        string? signTool = null;
        Version? latest = null;
        if (Directory.Exists(sdk))
        {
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
        }

        return signTool ?? throw new FileNotFoundException("Install x64 Windows SDK SignTool.");
    }

    /// <summary>Reads the embedded PKCS#7 entry from the PE certificate table.</summary>
    /// <param name="pe">The signed PE image.</param>
    /// <param name="stream">The stream underlying the PE reader.</param>
    /// <returns>The decoded Authenticode signature.</returns>
    /// <exception cref="BadImageFormatException">The image has no PE header.</exception>
    /// <exception cref="InvalidDataException">The embedded signature is malformed or missing.</exception>
    private static SignedCms ReadAuthenticode(PEReader pe, Stream stream)
    {
        var directory = (pe.PEHeaders.PEHeader ?? throw new BadImageFormatException("Missing PE header.")).CertificateTableDirectory;
        const int headerSize = 8;
        const int revision = 0x200;
        const int pkcsSignedData = 2;
        if (directory.RelativeVirtualAddress <= 0 || directory.Size <= headerSize
            || (long)directory.RelativeVirtualAddress + directory.Size > stream.Length)
        {
            throw new InvalidDataException("Missing or invalid Authenticode certificate table.");
        }

        stream.Position = directory.RelativeVirtualAddress;
        using var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        var length = reader.ReadInt32();
        if (length <= headerSize || length > directory.Size || reader.ReadUInt16() != revision || reader.ReadUInt16() != pkcsSignedData)
        {
            throw new InvalidDataException("Expected an embedded Authenticode signature.");
        }

        var cms = new SignedCms();
        cms.Decode(reader.ReadBytes(length - headerSize));
        return cms;
    }

    /// <summary>Returns the sole primary signer.</summary>
    /// <param name="cms">The signed message.</param>
    /// <returns>The primary signer.</returns>
    /// <exception cref="CryptographicException">The message does not have exactly one primary signer.</exception>
    private static SignerInfo GetSingleSigner(SignedCms cms) => cms.SignerInfos.Count == 1
        ? cms.SignerInfos[0]
        : throw new CryptographicException("Expected one primary signer.");

    /// <summary>Checks the signer role encoded by the NuGet commitment attribute.</summary>
    /// <param name="signer">The signer or countersigner.</param>
    /// <param name="expected">The OID of the expected commitment.</param>
    /// <exception cref="CryptographicException">The signer has a different role.</exception>
    private static void VerifyCommitment(SignerInfo signer, string expected)
    {
        var attribute = new AsnReader(ReadAttribute(signer.SignedAttributes, CommitmentType), AsnEncodingRules.DER);
        if (attribute.ReadSequence().ReadObjectIdentifier() != expected)
        {
            throw new CryptographicException($"Expected signature commitment type {expected}.");
        }

        attribute.ThrowIfNotEmpty();
    }

    /// <summary>Checks the signer pin and reports the timestamp verified by NuGet or SignTool.</summary>
    /// <param name="info">The timestamped signer.</param>
    /// <param name="pin">The expected SHA-256 certificate fingerprint.</param>
    /// <param name="timestampOid">The RFC 3161 attribute OID for this signature format.</param>
    /// <param name="label">The signature role or target framework.</param>
    /// <returns>The verified identity and timestamp for the evidence log.</returns>
    /// <exception cref="CryptographicException">The signer or timestamp is not as expected.</exception>
    private static string VerifySigner(SignerInfo info, string pin, string timestampOid, string label)
    {
        using var signer = info.Certificate ?? throw new CryptographicException($"Missing {label} certificate.");
        var fingerprint = signer.GetCertHash(HashAlgorithmName.SHA256);
        if (!CryptographicOperations.FixedTimeEquals(fingerprint, Convert.FromHexString(pin)))
        {
            throw new CryptographicException($"Unexpected signer for {label}.");
        }

        var timestamp = ReadAttribute(info.UnsignedAttributes, timestampOid);
        if (!Rfc3161TimestampToken.TryDecode(timestamp, out var token, out var bytesRead) || bytesRead != timestamp.Length)
        {
            throw new CryptographicException($"Invalid RFC 3161 timestamp for {label}.");
        }

        return $"{label}: {signer.Subject}; SHA-256 {Convert.ToHexString(fingerprint)}; timestamp {token.TokenInfo.Timestamp.UtcDateTime:O}.";
    }

    /// <summary>Reads a required single-valued signature attribute without accepting duplicates.</summary>
    /// <param name="attributes">The signed or unsigned attributes of one signer.</param>
    /// <param name="oid">The required attribute OID.</param>
    /// <returns>The encoded attribute value.</returns>
    /// <exception cref="CryptographicException">The attribute is missing, duplicated or multi-valued.</exception>
    private static byte[] ReadAttribute(CryptographicAttributeObjectCollection attributes, string oid)
    {
        byte[]? value = null;
        foreach (var attribute in attributes)
        {
            if (attribute.Oid.Value != oid)
            {
                continue;
            }

            if (value is not null || attribute.Values.Count != 1)
            {
                throw new CryptographicException($"Invalid signature attribute {oid}.");
            }

            value = attribute.Values[0].RawData;
        }

        return value ?? throw new CryptographicException($"Missing signature attribute {oid}.");
    }
}
