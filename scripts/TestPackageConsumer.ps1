param(
    [Parameter(Mandatory)]
    [ValidateSet('net10.0', 'net11.0')]
    [string] $Framework
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$root = [IO.Directory]::CreateTempSubdirectory('reactivedb-consumer-')
$nodeReuse = $env:MSBUILDDISABLENODEREUSE
try {
    $env:MSBUILDDISABLENODEREUSE = '1'
    $feed = Join-Path $root.FullName 'feed'
    $cache = Join-Path $root.FullName 'packages'
    $output = Join-Path $root.FullName 'native'
    $project = Join-Path $root.FullName 'Smoke.csproj'
    $config = Join-Path $root.FullName 'NuGet.Config'
    $library = Join-Path $repo 'src/ReactiveDB/ReactiveDB.csproj'
    dotnet pack $library -c Release --no-build -warnaserror -o $feed
    if ($LASTEXITCODE) { throw 'Packing ReactiveDB failed.' }

    $packages = @(Get-ChildItem -LiteralPath $feed -Filter 'ReactiveDB.*.nupkg' -File)
    if ($packages.Count -ne 1) { throw 'Expected one locally built package.' }
    $package = $packages[0]
    $version = $package.BaseName.Substring('ReactiveDB.'.Length)
    if ($version -notmatch '^[0-9]+\.[0-9]+\.[0-9]+(?:-[a-zA-Z0-9.-]+)?$') { throw 'Invalid package version.' }
    Copy-Item -Path (Join-Path $repo 'samples/Smoke/*.cs') -Destination $root.FullName
    @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>$Framework</TargetFramework>
    <OutputType>Exe</OutputType>
    <PublishAot>true</PublishAot>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <Features Condition="'$Framework' == 'net11.0'">runtime-async=on</Features>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="ReactiveDB" Version="[$version]" />
  </ItemGroup>
</Project>
"@ | Set-Content -LiteralPath $project
    @"
<configuration>
  <packageSources>
    <clear />
    <add key="local" value="./feed" />
    <add key="nuget" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="local"><package pattern="ReactiveDB" /></packageSource>
    <packageSource key="nuget"><package pattern="*" /></packageSource>
  </packageSourceMapping>
</configuration>
"@ | Set-Content -LiteralPath $config

    dotnet restore $project --configfile $config --packages $cache --use-current-runtime -warnaserror
    if ($LASTEXITCODE) { throw 'Isolated package restore failed.' }
    $installed = Join-Path $cache ("reactivedb/$version/$($package.Name)".ToLowerInvariant())
    if ((Get-FileHash -LiteralPath $installed).Hash -ne (Get-FileHash -LiteralPath $package.FullName).Hash) {
        throw 'The restored package differs from the local build.'
    }
    dotnet publish $project --disable-build-servers --no-restore -c Release --use-current-runtime -warnaserror -o $output
    if ($LASTEXITCODE) { throw 'Native consumer publish failed.' }
    $executable = if ($IsWindows) { 'Smoke.exe' } else { 'Smoke' }
    & (Join-Path $output $executable)
    if ($LASTEXITCODE) { throw "Consumer failed with exit code $LASTEXITCODE." }
    Write-Output "Verified ReactiveDB $version on $Framework from the local package."
} finally {
    $env:MSBUILDDISABLENODEREUSE = $nodeReuse
    if ($root.Parent.FullName -ne [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath()) -or !$root.Name.StartsWith('reactivedb-consumer-')) {
        throw 'Unexpected temporary directory.'
    }
    Remove-Item -LiteralPath $root.FullName -Recurse -Force
}
