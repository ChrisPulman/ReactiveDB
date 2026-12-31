# Arrow unions

`ArrowNestedType.SparseUnion(fields)` and `ArrowNestedType.DenseUnion(fields)` accept an ordered dictionary of named child descriptors. They assign type codes from zero in enumeration order and support one through 128 alternatives. Each value is an `ArrowUnionValue(int TypeId, object? Value)` containing the selected child code and payload. Child payloads follow their normal scalar or nested mapping.

```csharp
using ReactiveDB;

var alternatives = new Dictionary<string, ArrowNestedType>
{
    ["number"] = ArrowNestedType.Scalar(typeof(int)),
    ["text"] = ArrowNestedType.Scalar(typeof(string)),
};
var schema = new Dictionary<string, ArrowNestedType>
{
    ["choice"] = ArrowNestedType.DenseUnion(alternatives),
};
var value = new ArrowUnionValue(1, "selected text");
```

The existing nested stream and file writers support both layouts and all IPC compression modes. Sparse layouts store every child at parent length; dense layouts store selected child values and signed 32-bit offsets. Readers accept nonordinal type codes in external files and retain them during managed batch export. Type codes must be distinct and in the nonnegative signed-byte range. Missing codes default to child ordinals.

Unions have no parent validity bitmap. A tagged null payload retains its selected type. A bare null passed to the writer becomes a null payload of the first alternative, including null slots introduced by a containing struct or sparse union. Reading returns that tagged value. Use `new ArrowUnionValue(code, null)` when the null alternative matters.

The reader validates modes, child counts, type codes, parent null counts, sparse child lengths and dense offsets before selecting child values. Physical child slots consume the cell budget. Selected mutable payloads are copied with the existing bounded copy allowance, including repeated dense references. Managed values and snapshots copy union payloads recursively.

`ArrowUnionTests.RoundTripsAlternatives` covers stream and file framing, compression, scalar and nested alternatives and tagged nulls. `ArrowUnionFixtureTests.ReadsIndependentLayout` reads independent sparse and dense fixtures with implicit and nonordinal codes. `RejectsMetadata` and `RejectsSelections` cover malformed layouts.
