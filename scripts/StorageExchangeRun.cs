// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace ReactiveDB.Verification;

/// <summary>Publishes both Native AOT exchange executables from one package and runs every format and direction.</summary>
/// <param name="repository">Repository root.</param>
/// <param name="root">Owned temporary directory.</param>
internal sealed class StorageExchangeRun(string repository, string root)
{
    /// <summary>Temporary directory prefix.</summary>
    internal const string Prefix = "reactivedb-storage-exchange-";

    /// <summary>Report key for the executing runtime.</summary>
    private const string RuntimeKey = "runtime";

    /// <summary>Report key for the recovered commit version.</summary>
    private const string VersionKey = "version";

    /// <summary>Report key for the logical-value digest.</summary>
    private const string ValuesKey = "values-sha256";

    /// <summary>Report key for the typed-row digest.</summary>
    private const string TypedKey = "typed-sha256";

    /// <summary>Lowest target framework.</summary>
    private const string Net10 = "net10.0";

    /// <summary>Highest target framework.</summary>
    private const string Net11 = "net11.0";

    /// <summary>Build configuration.</summary>
    private const string Configuration = "Release";

    /// <summary>SDK host.</summary>
    private const string Host = "dotnet";

    /// <summary>Treats warnings as errors.</summary>
    private const string Strict = "-warnaserror";

    /// <summary>Publishes for the current machine.</summary>
    private const string Runtime = "--use-current-runtime";

    /// <summary>Executable name without extension.</summary>
    private const string Name = "ReactiveDB.StorageExchange";

    /// <summary>Accepted package version shape.</summary>
    private static readonly Regex PackageVersion = new(@"\A[0-9]+\.[0-9]+\.[0-9]+(?:-[a-zA-Z0-9.-]+)?\z", RegexOptions.NonBacktracking);

    /// <summary>Published executables by target framework.</summary>
    private readonly Dictionary<string, string> _executables = [with(StringComparer.Ordinal)];

    /// <summary>Gets the local package feed.</summary>
    private string Feed => Path.Combine(root, "feed");

    /// <summary>Gets the isolated package cache.</summary>
    private string Cache => Path.Combine(root, "packages");

    /// <summary>Gets the restore configuration.</summary>
    private string Config => Path.Combine(root, "NuGet.Config");

    /// <summary>Packs or copies the package, publishes both executables and exchanges both formats in both directions.</summary>
    /// <param name="args">Optional package path and version.</param>
    /// <returns>Completion after every exchange passes.</returns>
    /// <exception cref="InvalidDataException">A package, executable, file or recovered result is invalid.</exception>
    internal async Task RunAsync(string[] args)
    {
        var package = await PreparePackageAsync(args);
        var version = Path.GetFileNameWithoutExtension(package)["ReactiveDB.".Length..];
        if (!PackageVersion.IsMatch(version))
        {
            throw new InvalidDataException("Invalid package version.");
        }

        await File.WriteAllTextAsync(Config, """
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
            """);

        // The projects are separate, so both are published at the same time.
        var published = await Task.WhenAll(PublishAsync(Net10, version), PublishAsync(Net11, version));
        _executables[Net10] = published[0];
        _executables[Net11] = published[1];
        var installed = Path.Combine(Cache, "reactivedb", version.ToLowerInvariant(), Path.GetFileName(package).ToLowerInvariant());
        var localHash = await StorageExchangeFiles.HashFileAsync(package);
        var installedHash = await StorageExchangeFiles.HashFileAsync(installed);
        if (!CryptographicOperations.FixedTimeEquals(localHash, installedHash))
        {
            throw new InvalidDataException($"Restored SHA256 {Convert.ToHexString(installedHash)} differs from local SHA256 {Convert.ToHexString(localHash)}.");
        }

        foreach (var format in (string[])["legacy", "paged", "format3"])
        {
            await ExchangeAsync(format, Net10, Net11);
            await ExchangeAsync(format, Net11, Net10);
        }

        await Console.Out.WriteLineAsync(
            $"PASS: ReactiveDB {version} legacy, RDBPAGE1 and allocated RDBRX003 checkpoints with WAL exchanged between .NET 10 and .NET 11 Native AOT in both directions.");
    }

    /// <summary>Reads one report value.</summary>
    /// <param name="values">Parsed report.</param>
    /// <param name="key">Report key.</param>
    /// <returns>The parsed version.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static long ReadVersion(Dictionary<string, string> values, string key) =>
        long.Parse(values[key], NumberStyles.None, CultureInfo.InvariantCulture);

    /// <summary>Parses key/value report lines and checks the executing runtime.</summary>
    /// <param name="output">Standard output.</param>
    /// <param name="framework">Expected framework.</param>
    /// <returns>The report.</returns>
    /// <exception cref="InvalidDataException">The executable ran on an unexpected runtime.</exception>
    private static Dictionary<string, string> Parse(string output, string framework)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var separator = line.IndexOf('=', StringComparison.Ordinal);
            if (separator > 0)
            {
                values[line[..separator]] = line[(separator + 1)..];
            }
        }

        var expected = framework == Net10 ? ".NET 10." : ".NET 11.";
        if (!values.TryGetValue(RuntimeKey, out var runtime) || !runtime.StartsWith(expected, StringComparison.Ordinal))
        {
            throw new InvalidDataException($"Expected the {framework} executable to report {expected} but it reported '{runtime}'.");
        }

        return values;
    }

    /// <summary>Uses a supplied package or packs the current source strictly.</summary>
    /// <param name="args">Optional package path and version.</param>
    /// <returns>The single package in the local feed.</returns>
    /// <exception cref="InvalidDataException">The package is missing or ambiguous.</exception>
    private async Task<string> PreparePackageAsync(string[] args)
    {
        if (args is [var path, var expectedVersion])
        {
            var supplied = Path.GetFullPath(path);
            if (!File.Exists(supplied) || !string.Equals(Path.GetFileName(supplied), $"ReactiveDB.{expectedVersion}.nupkg", StringComparison.Ordinal))
            {
                throw new InvalidDataException("Expected an existing package matching the supplied version.");
            }

            _ = Directory.CreateDirectory(Feed);
            File.Copy(supplied, Path.Combine(Feed, Path.GetFileName(supplied)));
        }
        else
        {
            _ = await StorageExchangeProcess.RunAsync(Host, "pack", Path.Combine(repository, "src", "ReactiveDB", "ReactiveDB.csproj"), "-c", Configuration, Strict, "-o", Feed);
        }

        return Directory.GetFiles(Feed, "ReactiveDB.*.nupkg") is [var package] ? package : throw new InvalidDataException("Expected one ReactiveDB package.");
    }

    /// <summary>Publishes the exchange source against the exact package as a Native AOT executable.</summary>
    /// <param name="framework">Target framework.</param>
    /// <param name="version">Exact package version.</param>
    /// <returns>Executable path.</returns>
    /// <exception cref="InvalidDataException">The output is not a Native AOT executable.</exception>
    private async Task<string> PublishAsync(string framework, string version)
    {
        var project = Directory.CreateDirectory(Path.Combine(root, framework)).FullName;
        foreach (var file in Directory.EnumerateFiles(Path.Combine(repository, "tests", Name), "*.cs"))
        {
            File.Copy(file, Path.Combine(project, Path.GetFileName(file)));
        }

        var projectFile = Path.Combine(project, $"{Name}.csproj");
        await File.WriteAllTextAsync(projectFile, $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>{framework}</TargetFramework>
                <OutputType>Exe</OutputType>
                <PublishAot>true</PublishAot>
                <ImplicitUsings>enable</ImplicitUsings>
                <Nullable>enable</Nullable>
                <Features Condition="'{framework}' == '{Net11}'">runtime-async=on</Features>
              </PropertyGroup>
              <ItemGroup>
                <PackageReference Include="ReactiveDB" Version="[{version}]" />
              </ItemGroup>
            </Project>
            """);
        var output = Path.Combine(root, $"native-{framework}");
        _ = await StorageExchangeProcess.RunAsync(Host, "restore", projectFile, "--configfile", Config, "--packages", Cache, Runtime, Strict);
        _ = await StorageExchangeProcess.RunAsync(Host, "publish", projectFile, "--disable-build-servers", "--no-restore", "-c", Configuration, Runtime, Strict, "-o", output);
        var executable = Path.Combine(output, OperatingSystem.IsWindows() ? $"{Name}.exe" : Name);
        string[] managed = ["ReactiveDB.dll", $"{Name}.dll", $"{Name}.runtimeconfig.json"];
        if (!File.Exists(executable) || Array.Exists(managed, name => File.Exists(Path.Combine(output, name))))
        {
            throw new InvalidDataException($"The {framework} publish output is not a Native AOT executable.");
        }

        return executable;
    }

    /// <summary>Writes on one runtime, inspects the bytes and reads on the other runtime.</summary>
    /// <param name="format">Checkpoint representation.</param>
    /// <param name="writer">Writing framework.</param>
    /// <param name="reader">Reading framework.</param>
    /// <returns>Completion after verification.</returns>
    /// <exception cref="InvalidDataException">The reader recovered different contents or changed the files.</exception>
    private async Task ExchangeAsync(string format, string writer, string reader)
    {
        var directory = Directory.CreateDirectory(Path.Combine(root, $"{format}-{writer}-to-{reader}")).FullName;
        var path = Path.Combine(directory, "exchange.dbrx");
        var written = Parse(await StorageExchangeProcess.RunAsync(_executables[writer], "write", path, format), writer);
        var finalVersion = ReadVersion(written, VersionKey);
        var identity = await StorageExchangeFiles.InspectAsync(path, format, ReadVersion(written, "checkpoint-version"), finalVersion);
        var before = await StorageExchangeFiles.HashTreeAsync(directory);
        var read = Parse(await StorageExchangeProcess.RunAsync(_executables[reader], "read", path), reader);
        var after = await StorageExchangeFiles.HashTreeAsync(directory);
        if (ReadVersion(read, VersionKey) != finalVersion || !string.Equals(read[ValuesKey], written[ValuesKey], StringComparison.Ordinal)
            || !string.Equals(read[TypedKey], written[TypedKey], StringComparison.Ordinal))
        {
            throw new InvalidDataException($"{reader} recovered a different commit or logical contents from the {writer} {format} files.");
        }

        if (!string.Equals(before, after, StringComparison.Ordinal))
        {
            throw new InvalidDataException($"Opening {format} files on {reader} changed the files written by {writer}.");
        }

        await Console.Out.WriteLineAsync(
            $"PASS: {format} {writer} ({written[RuntimeKey]}) -> {reader} ({read[RuntimeKey]}): {identity}; "
            + $"SQL values SHA-256 {read[ValuesKey]}; typed rows SHA-256 {read[TypedKey]}; file bytes unchanged by open.");
    }
}
