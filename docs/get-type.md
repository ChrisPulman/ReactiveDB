# Logical type inspection

GET_TYPE(expression) returns an immutable SqlLogicalType descriptor from expression metadata. Typed nulls retain their declared type. Inspection never invokes the operand, including volatile UUID, random, sequence, and failing cast expressions. Numeric operator metadata propagates while binding inspection operands.

Expressions without declared metadata must use an explicit cast, for example GET_TYPE(CAST(value AS INTEGER)). Invalid arity and missing metadata raise FormatException. TYPEOF and PG_TYPEOF continue to return text.
