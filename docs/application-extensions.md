# Application extensions

An application lists its extensions in an `ApplicationExtensionManifest`. SQL `LOAD` activates them. Everything is compiled into the application. There is no download, reflection or dynamic loading.

```csharp
using ReactiveDB;

var pricing = new ApplicationExtension("pricing", "1.0.0", ["app_net"], (context, token) =>
{
    var rate = int.Parse(context.Configuration["rate"]);
    var net = ApplicationScalarFunction.Create<int, int>("app_net", gross => gross * 100 / (100 + rate));
    return ValueTask.FromResult(new ApplicationExtensionServices { Scalars = [net] });
})
{
    ConfigurationKeys = ["rate"],
    RequiredCapabilities = ["pricing"],
};

var policy = new ExtensionHostPolicy(
    ["pricing"],
    new Dictionary<string, string> { ["rate"] = "19" },
    memoryLimit: 64 * 1024 * 1024,
    concurrencyLimit: 8);

var manifest = new ApplicationExtensionManifest().Register(pricing).WithPolicy(policy);
var database = Database.Create(manifest);
await database.ExecuteSqlAsync("LOAD pricing", CancellationToken.None);
```

For a file, set `DatabaseFileOptions.Extensions` and call `DatabaseFile.OpenAsync`. The file releases its extensions when it is disposed. For an in-memory database, call `ReleaseExtensionsAsync`.

## Registration

Registration is explicit and typed. No source generator is involved. `Register` accepts an `ApplicationExtension` and the existing scalar, table and aggregate bundles. A manifest is immutable and several databases can use it. Each database has its own activation state.

The description contains the identity, semantic version, engine contract range, dependencies, function names, configuration keys, required capabilities, secrets and catalog capabilities. `Database.Create`, `DatabaseFile.OpenAsync` and `ResolveActivationOrder` check the whole graph before any callback runs. Repeated identities, repeated function names, missing dependencies, cycles and unsupported contracts throw `InvalidOperationException`.

Dependencies activate first. The activated functions must equal the declared names. If an activation fails, nothing becomes visible and the `Resource` of the extension is disposed.

## Host policy

| Grant | Default with a policy | Default without a policy |
| --- | --- | --- |
| Named capabilities, configuration | Only what the constructor receives | None |
| Memory and concurrency | The constructor values | No limit |
| `FileRoots`, `AllowFileWrites` | None, `false` | None, `false` |
| `EndpointPatterns` | None | None |
| `Secrets` | None | None |
| `AllowExperimental` | `true` | `true` |

The scalar, table and aggregate bundles declare no requirements, so existing hosts work without a policy as before. A policy with a concurrency limit of zero refuses every `LOAD`, also for built-in extensions. There is no SQL setting for the policy, so SQL cannot widen it. Databases that use the same policy instance share its limits.

The policy controls the services of `ExtensionActivationContext`. It is not a sandbox. An extension is code of the application and can call .NET APIs directly.

- `Files.Resolve`, `OpenRead` and `OpenWrite` normalize a path, require it to be inside a granted directory and refuse links, network shares and URLs.
- `Endpoints.Authorize` checks scheme, host, port and path prefix. `*.` before the host covers its subdomains only. User information in an address is refused. The service does not open connections.
- `Endpoints.AuthorizeRedirect` checks a redirect again and refuses to send credentials to another scheme, host or port. Disable automatic redirects in the HTTP client and call it for each redirect.
- `Secrets.GetAsync` reads a secret that the extension declares in `SecretNames` and the host grants. The resolver runs for every call. The engine does not store the value.
- `ReserveMemory` and `BeginWork` count memory and running operations. The limits apply to what an extension reports. The engine counts each table scan and each activation itself. Reservations end when they are disposed or when the extension is released.
- `Catalog` is the latest committed snapshot. `ReadObject` reads an [object of the extension](extension-objects.md).

## Errors

Failures throw `ExtensionException` with a `Code`, the extension name and the phase. The message starts with a stable text such as `ExtensionCapabilityDenied`. It never contains the message of a callback, a path, an address or a secret value. Only the type name of a callback exception is kept. The `SqlDiagnostic` code is `SQL_EXTENSION`.

After a failed `LOAD`, `failure_code` in the [extension catalog](extension-catalog-relation.md) is `PolicyDenied`, `ResourceLimit` or `ActivationFailed`. A later successful `LOAD` resets it to `None`. A cancelled `LOAD` is not recorded.

## Experimental features

Set `ExperimentalCapability` to mark an extension as experimental. The `experimental` column of the catalog shows this before and after activation. With `AllowExperimental = false`, `LOAD` and every statement that calls one of its functions fail. The error names the capability and the setting to change.

## Limits

- Scalar functions run row by row and cannot reserve resources for each call through the engine.
- `Database.FromCheckpointAsync` does not accept a manifest. The restored database contains only the built-in extensions.
