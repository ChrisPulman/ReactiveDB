// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

var work = Path.GetFullPath("artifacts/update-desktop-proof");

var generator = Path.Combine(work, "signer");

_ = Directory.CreateDirectory(generator);

var entry = Path.Combine("tests", "ReactiveDB.UI.DesktopProof", "SignerProgram.cs");

if (File.Exists(entry))
{
    File.Copy(entry, Path.Combine(generator, "Program.cs"), true);
}

var source = File.ReadAllText("tests/ReactiveDB.UI.Tests/Updates/ManifestTrustTests.cs");

var start = source.IndexOf("    private sealed class TrustFixture", StringComparison.Ordinal);

var fixture = source[start..source.LastIndexOf('}')].Trim()
    .Replace("private sealed class TrustFixture", "internal sealed class TrustFixture", StringComparison.Ordinal)
    .Replace("internal TrustFixture()", "internal TrustFixture(byte[] manifest)", StringComparison.Ordinal)
    .Replace("var request = new CertificateRequest(\"CN=Test Authority\"", "Manifest = manifest;\n            var request = new CertificateRequest(\"CN=Test Authority\"", StringComparison.Ordinal);

var classStart = fixture.IndexOf('{') + 1;

fixture = fixture.Insert(classStart, "\n" + """
        /// <summary>Fixture publisher.</summary>
        private const string Publisher = "CN=Release Publisher";

""");

fixture = fixture.Replace(
    "        /// <summary>Root private key.</summary>",
    "        /// <summary>Supplied manifest.</summary>\n        private readonly byte[] _manifest;\n\n        /// <summary>Root private key.</summary>",
    StringComparison.Ordinal)
    .Replace("Manifest = manifest", "_manifest = manifest", StringComparison.Ordinal)
    .Replace("manifest ?? Manifest", "manifest ?? _manifest", StringComparison.Ordinal)
    .Replace("new(Manifest)", "new(_manifest)", StringComparison.Ordinal)
    .Replace(
        "        internal TrustFixture(byte[] manifest)",
        "        /// <param name=\"manifest\">Supplied manifest.</param>\n        internal TrustFixture(byte[] manifest)",
        StringComparison.Ordinal);

const string Usings = """
using System.Formats.Asn1;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using ReactiveDB.UI.Updates;

namespace DesktopProof;

/// <summary>Isolated synthetic release signer.</summary>
""";

fixture = fixture.Replace("\n    ", "\n", StringComparison.Ordinal);

File.WriteAllText(Path.Combine(generator, "TrustFixture.cs"), $"{source[..source.IndexOf("using System.Formats", StringComparison.Ordinal)]}{Usings}\n{fixture}\n");

File.WriteAllText(Path.Combine(generator, "Signer.csproj"), """
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFrameworks>net10.0</TargetFrameworks></PropertyGroup>
  <ItemGroup>
    <PackageReference Include="System.Security.Cryptography.Pkcs"/>
    <Compile Include="../../../apps/ReactiveDB.UI/Updates/ManifestTrust.cs" Link="ManifestTrust.cs"/>
  </ItemGroup>
</Project>
""");
