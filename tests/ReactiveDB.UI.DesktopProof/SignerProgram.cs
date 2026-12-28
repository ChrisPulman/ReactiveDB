// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using DesktopProof;

var work = Path.GetFullPath("artifacts/update-desktop-proof");

var server = Path.Combine(work, "server");

_ = Directory.CreateDirectory(server);

var version = args[0];

if (version == "3.0.0")
{
    File.WriteAllText(Path.Combine(work, "fail-startup"), string.Empty);
}

var folder = Path.GetFullPath(args[1]);

var archiveName = $"ReactiveDB.UI-{version}-win-x64.zip";

var archive = Path.Combine(server, archiveName);

File.Delete(archive);

using (var zip = ZipFile.Open(archive, ZipArchiveMode.Create))
{
    foreach (var path in Directory.EnumerateFiles(folder))
    {
        if (Path.GetExtension(path) != ".pdb")
        {
            _ = zip.CreateEntryFromFile(path, $"ReactiveDB/{Path.GetFileName(path)}");
        }
    }
}

using var stream = File.OpenRead(archive);

var hash = Convert.ToHexStringLower(SHA256.HashData(stream));

var manifestName = $"ReactiveDB.UI-{version}-manifest.json";

var manifest = Encoding.UTF8.GetBytes($$"""
{"schema":1,"version":"{{version}}","files":[{"rid":"win-x64","name":"{{archiveName}}","size":{{stream.Length}},"sha256":"{{hash}}"}]}
""");

using var fixture = new TrustFixture(manifest);

var signature = fixture.Sign();

fixture.Verify(signature);

File.WriteAllBytes(Path.Combine(server, manifestName), manifest);

File.WriteAllBytes(Path.Combine(server, $"{manifestName}.p7s"), signature);

File.WriteAllBytes(Path.Combine(work, "fixture-root.cer"), fixture.Roots[0].Export(X509ContentType.Cert));

File.WriteAllText(Path.Combine(server, "latest"), $$"""
{"tag_name":"v{{version}}","draft":false,"prerelease":false,"assets":[
{"name":"{{manifestName}}","browser_download_url":"http://127.0.0.1:38671/{{manifestName}}"},
{"name":"{{manifestName}}.p7s","browser_download_url":"http://127.0.0.1:38671/{{manifestName}}.p7s"},
{"name":"{{archiveName}}","browser_download_url":"http://127.0.0.1:38671/{{archiveName}}"}]}
""");
