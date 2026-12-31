# Borrowed managed Arrow batches

`ArrowIpc.BorrowBatch(schema, columns, length)` accepts an ordered
`IReadOnlyDictionary<string, ArrowNestedType>` and one `object?[]` per field.
Each column must contain exactly `length` values. Schema metadata and the list
of column references are captured immediately. The column arrays and their
mutable descendants remain caller-owned and are retained directly.

Keep the arrays and all their mutable descendants unchanged until every batch,
slice, query, or asynchronous export using them has finished. The library never
disposes these inputs. There is no ownership transfer and no release callback.
`IsBorrowed` identifies batches and slices with this lifetime contract.

Call `batch.ToOwned()` to copy the visible window and all mutable descendants.
After existing operations using borrowed windows finish, the caller can reuse
the original storage while the owned batch remains readable. `GetValue` still
returns independent mutable values, as it does for decoded batches.

The factory validates dimensions, schema limits, and value shapes before
returning. Validation can allocate temporary value snapshots; they are not
retained. Export uses the existing IPC encoders and allocates encoded buffers.
This API exchanges managed logical columns; it does not borrow raw IPC buffers
or promise a conversion-free Arrow physical layout.
