# Extension sketches

`ExtensionSketch<TState>` stores and merges approximate states, such as distinct counts, and refuses to combine states that do not belong together.

`ExtensionSketchDescriptor` declares the algorithm name, payload version, hash seed, error bound and confidence. `Write` stores these values and a checksum with the payload. `Read` and `Merge` compare them. A different name, seed, error bound or confidence, or a newer version, throws `ExtensionException` with the code `SketchIncompatible` and names the field. Damaged bytes throw `InvalidDataException`. Earlier payload versions are passed to `Decode` with their version number, and the merged result has the current version.

Implement `Encode`, `Decode` and `Combine`. The error bound is a declaration of the implementation. The engine compares it but does not measure it.

Application functions exchange `string` values, not `BLOB` values. To use a sketch in SQL, return `Convert.ToBase64String(sketch.Write(state))` from an [application aggregate](application-aggregate-extensions.md) and merge such values with a second aggregate. A sketch can also be stored as an [extension object](extension-objects.md).

The built-in approximate aggregates do not use this format and do not export their states.
