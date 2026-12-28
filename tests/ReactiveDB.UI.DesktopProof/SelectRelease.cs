// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

var version = args[0];

var manifestName = $"ReactiveDB.UI-{version}-manifest.json";

var archiveName = $"ReactiveDB.UI-{version}-win-x64.zip";

File.WriteAllText(Path.GetFullPath("artifacts/update-desktop-proof/server/latest"), $$"""
{"tag_name":"v{{version}}","draft":false,"prerelease":false,"assets":[
{"name":"{{manifestName}}","browser_download_url":"http://127.0.0.1:38671/{{manifestName}}"},
{"name":"{{manifestName}}.p7s","browser_download_url":"http://127.0.0.1:38671/{{manifestName}}.p7s"},
{"name":"{{archiveName}}","browser_download_url":"http://127.0.0.1:38671/{{archiveName}}"}]}
""");
