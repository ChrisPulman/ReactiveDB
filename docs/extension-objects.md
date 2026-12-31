# Extension objects

An extension can store versioned binary objects, such as a model or a dictionary, in the database file. Objects are part of a transaction, the journal, checkpoints, backups and encryption, like tables.

Declare a `StorageVersion` of 1 or more in the [application extension](application-extensions.md):

```csharp
using ReactiveDB;

var search = new ApplicationExtension("search", "1.0.0", [], static (context, token) =>
    ValueTask.FromResult(new ApplicationExtensionServices()))
{
    StorageVersion = 1,
};
var database = Database.Create(new ApplicationExtensionManifest().Register(search));
await database.ExecuteSqlAsync("LOAD search", CancellationToken.None);

byte[] modelBytes = [1, 2, 3];
await database.WriteAsync((transaction, token) =>
{
    transaction.WriteExtensionObject("search", "models/main", modelBytes);
    return ValueTask.CompletedTask;
}, CancellationToken.None);

var stored = database.Current.ReadExtensionObject("search", "models/main");
Console.WriteLine(stored?.Payload.Length);
// Prints 3.
```

During activation, `ExtensionActivationContext.ReadObject` reads the objects of the extension that is being loaded.

Names are case-sensitive and have 1 to 128 ASCII letters, digits, dots, slashes, underscores or hyphens. A payload has at most 16 MiB (`ExtensionObject.MaximumPayloadBytes`). Each change writes the whole payload to the journal, so split large state into several objects.

## Versions and missing extensions

Each object records the storage version of the extension that wrote it. A newer extension must read all earlier versions. Writing an object stores the current version.

A file always opens, also without the extension. Tables stay usable, and checkpoints keep the stored bytes. Reading, replacing or removing an object throws `ExtensionException`:

| Code | Cause |
| --- | --- |
| `NotBundled` | The manifest does not contain the extension. |
| `NotLoaded` | The extension is registered but `LOAD` did not run. |
| `StorageVersionUnsupported` | The extension declares no storage version, or is older than the object. |

`information_schema.extension_objects` lists `extension_name`, `object_name`, `storage_version`, `payload_bytes` and `available`, also for missing extensions. It does not show payloads.

## File format

A catalog with extension objects uses the payload versions `ReactiveDB/Checkpoint11` and `ReactiveDB/WAL10`. Each object is one reserved entry with its key, version and Base64 payload. Releases without this feature refuse such a file with a version error and do not change it. A catalog without objects keeps the earlier versions. After the last object is removed, the next checkpoint uses the earlier version again. The journal segment that removes the last object still uses `WAL10`, so an older release can open the file only after a checkpoint.

## Limits

`EXPORT DATABASE` does not export extension objects. Use a [backup](operations.md) to copy them.
