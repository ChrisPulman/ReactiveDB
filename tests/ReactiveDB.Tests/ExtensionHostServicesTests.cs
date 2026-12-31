// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the files, endpoints, secrets and reservations that a host grants to extensions.</summary>
public sealed class ExtensionHostServicesTests
{
    /// <summary>Extension under test.</summary>
    private const string Name = "alpha";

    /// <summary>File inside the granted directory.</summary>
    private const string FileName = "data.txt";

    /// <summary>Granted secret.</summary>
    private const string Token = "token";

    /// <summary>Secret whose resolver fails.</summary>
    private const string Broken = "broken";

    /// <summary>Granted address.</summary>
    private const string Api = "https://api.example.com/v1/items";

    /// <summary>Paths outside the granted roots, remote paths and writes are refused without repeating the path.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task FilesStayInsideTheRoots()
    {
        var root = Directory.CreateTempSubdirectory("reactivedb-ext-");
        var second = Directory.CreateTempSubdirectory("reactivedb-ext-");
        try
        {
            var denied = new ExtensionFileAccess(Name, ExtensionFixture.Policy());
            await PathDeniedAsync(() => denied.Resolve(FileName));
            var policy = new ExtensionHostPolicy([], new Dictionary<string, string>(), 0, 0) { FileRoots = [root.FullName, second.FullName] };
            await Assert.That(policy.FileRoots.Count).IsEqualTo(policy.Files.Length);
            var readable = new ExtensionFileAccess(Name, policy);
            await PathDeniedAsync(() => readable.OpenWrite(FileName));
            var writable = new ExtensionFileAccess(Name, new([], new Dictionary<string, string>(), 0, 0) { FileRoots = [root.FullName, second.FullName], AllowFileWrites = true });
            await using (var output = writable.OpenWrite(FileName))
            {
                output.WriteByte(1);
            }

            await using (var input = readable.OpenRead(FileName))
            {
                await Assert.That(input.ReadByte()).IsEqualTo(1);
            }

            await Assert.That(readable.Resolve(Path.Combine(second.FullName, "sub", "..", FileName))).IsEqualTo(Path.Combine(second.FullName, FileName));
            string[] refused =
            [
                Path.Combine("..", FileName),
                Path.Combine(Path.GetTempPath(), ExtensionFixture.Secret),
                $"{root.FullName}-other",
                "https://example.com/data.txt",
                "\0",
                @"\\server\share\data.txt",
            ];
            foreach (var path in refused)
            {
                await PathDeniedAsync(() => readable.Resolve(path));
            }
        }
        finally
        {
            root.Delete(true);
            second.Delete(true);
        }

        static async Task PathDeniedAsync(Func<object> open)
        {
            var error = await Assert.That(open).Throws<ExtensionException>();
            await Assert.That(error!.Code).IsEqualTo(ExtensionErrorCode.PathDenied);
            await Assert.That(error.Message).DoesNotContain(ExtensionFixture.Secret);
        }
    }

    /// <summary>Only granted origins and prefixes are authorized.</summary>
    /// <param name="address">Requested address.</param>
    /// <param name="granted">Expected decision.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(Api, true)]
    [Arguments("https://api.example.com/v1", true)]
    [Arguments("https://API.example.com:443/v1/items?q=1", true)]
    [Arguments("https://api.example.com/v1x", false)]
    [Arguments("https://api.example.com/v1/../admin", false)]
    [Arguments("https://api.example.com/v1/..%2fadmin", false)]
    [Arguments("https://api.example.com/v1/..%5Cadmin", false)]
    [Arguments("http://api.example.com/v1/items", false)]
    [Arguments("https://api.example.com:8443/v1/items", false)]
    [Arguments("https://user:hunter2@api.example.com/v1/items", false)]
    [Arguments("https://api.example.com.evil.test/v1/items", false)]
    [Arguments("https://eu.files.example.com/any%2fpath", true)]
    [Arguments("https://files.example.com/any", false)]
    [Arguments("https://evilfiles.example.com/any", false)]
    [Arguments("http://localhost:8080/base/item", true)]
    [Arguments("http://localhost:8080/base", false)]
    [Arguments("relative/path", false)]
    public async Task EndpointsMatchPatterns(string address, bool granted)
    {
        var access = new ExtensionEndpointAccess(Name, Endpoints());
        var uri = new Uri(address, UriKind.RelativeOrAbsolute);
        if (granted)
        {
            await Assert.That(access.Authorize(uri)).IsSameReferenceAs(uri);
            return;
        }

        var error = await Assert.That(() => access.Authorize(uri)).Throws<ExtensionException>();
        await Assert.That(error!.Code).IsEqualTo(ExtensionErrorCode.EndpointDenied);
        await Assert.That(error.Message).DoesNotContain(ExtensionFixture.Secret);
    }

    /// <summary>Addresses that keep dot segments cannot leave the granted path, directly or as a redirect.</summary>
    /// <param name="address">Address without path canonicalization.</param>
    /// <param name="granted">Whether the policy grants it.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("https://api.example.com/v1/items", true)]
    [Arguments("https://api.example.com/v1/../admin", false)]
    [Arguments("https://api.example.com/v1/%2e%2e/admin", false)]
    [Arguments("https://api.example.com/v1/..\\admin", false)]
    [Arguments("https://api.example.com/other/../v1/items", false)]
    public async Task RawAddressesCannotLeaveThePrefix(string address, bool granted)
    {
        var access = new ExtensionEndpointAccess(Name, Endpoints());
        var uri = new Uri(address, new UriCreationOptions { DangerousDisablePathAndQueryCanonicalization = true });
        if (granted)
        {
            await Assert.That(access.Authorize(uri)).IsSameReferenceAs(uri);
            await Assert.That(access.AuthorizeRedirect(new(Api), uri, true)).IsEqualTo(uri);
            return;
        }

        var error = await Assert.That(() => access.Authorize(uri)).Throws<ExtensionException>();
        await Assert.That(error!.Code).IsEqualTo(ExtensionErrorCode.EndpointDenied);
        await Assert.That(() => access.AuthorizeRedirect(new(Api), uri, false)).Throws<ExtensionException>();
    }

    /// <summary>Every redirect is checked again, and credentials stay on their origin.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RedirectsAreCheckedAgain()
    {
        var policy = Endpoints();
        await Assert.That(policy.EndpointPatterns.Count).IsEqualTo(policy.Endpoints.Length);
        var access = new ExtensionEndpointAccess(Name, policy);
        var source = new Uri(Api);
        var other = new Uri("https://eu.files.example.com/item");
        await Assert.That(access.AuthorizeRedirect(source, new("/v1/next", UriKind.Relative), true).AbsoluteUri).IsEqualTo("https://api.example.com/v1/next");
        await Assert.That(access.AuthorizeRedirect(source, other, false)).IsEqualTo(other);
        await Assert.That(() => access.AuthorizeRedirect(source, other, true)).Throws<ExtensionException>();
        await Assert.That(() => access.AuthorizeRedirect(source, new("https://evil.test/"), false)).Throws<ExtensionException>();
        await Assert.That(() => access.AuthorizeRedirect(new("https://evil.test/"), source, false)).Throws<ExtensionException>();
        await Assert.That(() => new ExtensionEndpointAccess(Name, ExtensionFixture.Policy()).Authorize(source)).Throws<ExtensionException>();
    }

    /// <summary>Ambiguous patterns are refused when the policy is created.</summary>
    /// <param name="pattern">Invalid pattern.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("example.com")]
    [Arguments("https://*.*.example.com/")]
    [Arguments("https://user@example.com/")]
    [Arguments("https://example.com/?q=1")]
    [Arguments("https://example.com/#part")]
    [Arguments("mailto:someone")]
    public async Task InvalidPatternsAreRefused(string pattern) =>
        await Assert.That(() => new ExtensionHostPolicy([], new Dictionary<string, string>(), 0, 0) { EndpointPatterns = [pattern] }).Throws<ArgumentException>();

    /// <summary>Secrets need a declaration and a grant, are read on each request and never appear in errors.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task SecretsAreDeclaredAndGranted()
    {
        var reads = 0;
        var policy = new ExtensionHostPolicy([], new Dictionary<string, string>(), 0, int.MaxValue)
        {
            Secrets = new Dictionary<string, ExtensionSecretResolver>
            {
                [Token] = (_, _) =>
                {
                    reads++;
                    return ValueTask.FromResult($"{ExtensionFixture.Secret}{reads}");
                },
                [Broken] = static (_, _) => throw new InvalidOperationException(ExtensionFixture.Secret),
                ["null"] = static (_, _) => ValueTask.FromResult<string>(null!),
            },
        };
        var access = new ExtensionSecretAccess(Name, [Token, Broken, "null"], policy);
        await Assert.That(await access.GetAsync(Token, CancellationToken.None)).IsEqualTo("hunter21");
        await Assert.That(await access.GetAsync(Token, CancellationToken.None)).IsEqualTo("hunter22");
        foreach (var name in new[] { Broken, "null", "undeclared" })
        {
            var error = await Assert.That(async () => await access.GetAsync(name, CancellationToken.None)).Throws<ExtensionException>();
            await Assert.That(error!.Code).IsEqualTo(ExtensionErrorCode.SecretDenied);
            await Assert.That(error.ToString()).DoesNotContain(ExtensionFixture.Secret);
        }

        using var source = new CancellationTokenSource();
        var secrets = new Dictionary<string, ExtensionSecretResolver> { [Token] = CancelAsync };
        var cancelling = new ExtensionSecretAccess(Name, [Token], new([], new Dictionary<string, string>(), 0, 0) { Secrets = secrets });
        await Assert.That(async () => await cancelling.GetAsync(Token, source.Token)).Throws<OperationCanceledException>();
        var extension = new ApplicationExtension(Name, ExtensionFixture.Version, [], static (_, _) => ValueTask.FromResult(new ApplicationExtensionServices())) { SecretNames = ["missing"] };
        var database = Database.Create(new ApplicationExtensionManifest().Register(extension).WithPolicy(policy));
        var refused = await Assert.That(async () => await database.ExecuteSqlAsync("LOAD alpha", CancellationToken.None)).Throws<ExtensionException>();
        await Assert.That(refused!.Code).IsEqualTo(ExtensionErrorCode.SecretDenied);

        async ValueTask<string> CancelAsync(string name, CancellationToken token)
        {
            await source.CancelAsync();
            token.ThrowIfCancellationRequested();
            return name;
        }
    }

    /// <summary>Reservations count against the policy and end with the extension.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ReservationsEndWithTheExtension()
    {
        const int limit = 100;
        const int part = 60;
        var policy = new ExtensionHostPolicy([], new Dictionary<string, string>(), limit, 1);
        ExtensionActivationContext? context = null;
        var database = Database.Create(new ApplicationExtensionManifest().Register(ExtensionFixture.Constant(Name, value => context = value)).WithPolicy(policy));
        _ = await database.ExecuteSqlAsync("LOAD alpha", CancellationToken.None);
        await Assert.That(context!.ExtensionName).IsEqualTo(Name);
        await Assert.That(context.Catalog).IsSameReferenceAs(database.Current);
        await Assert.That(context.Files).IsNotNull();
        await Assert.That(context.Endpoints).IsNotNull();
        await Assert.That(context.Secrets).IsNotNull();
        var memory = context.ReserveMemory(part);
        await Assert.That(policy.Budget.Usage).IsEqualTo(((long)part, 0));
        await Assert.That(() => context.ReserveMemory(part)).Throws<ExtensionException>();
        using (context.BeginWork(limit - part))
        {
            await Assert.That(policy.Budget.Usage).IsEqualTo(((long)limit, 1));
            await Assert.That(() => context.BeginWork(0)).Throws<ExtensionException>();
        }

        await Assert.That(policy.Budget.Usage).IsEqualTo(((long)part, 0));
        await database.ReleaseExtensionsAsync();
        await Assert.That(policy.Budget.Usage).IsEqualTo((0L, 0));
        memory.Dispose();
        await Assert.That(policy.Budget.Usage).IsEqualTo((0L, 0));
        await Assert.That(() => context.ReserveMemory(0)).Throws<ObjectDisposedException>();
    }

    /// <summary>Creates the endpoint grants of these tests.</summary>
    /// <returns>Host policy.</returns>
    private static ExtensionHostPolicy Endpoints() => new([], new Dictionary<string, string>(), 0, 0)
    {
        EndpointPatterns = ["https://api.example.com/v1", "https://*.files.example.com", "http://localhost:8080/base/"],
    };
}
