# SQL spatial joins

After `LOAD spatial`, a direct `ST_Intersects`, `ST_Contains` or `ST_Within`
condition between columns from opposite join inputs uses a statement-local
`SpatialEnvelopeIndex<int>` over the buffered right input. Either function
argument order is recognized. Column references may be qualified or
unambiguous bare names. More complex expressions retain the general predicate
join path.

```sql
SELECT p.id, s.id
FROM points p JOIN surfaces s ON ST_Intersects(p.shape, s.shape);
```

The packed binary envelope hierarchy uses inclusive XY bounds. It is only a
candidate filter: every candidate is evaluated by the complete bound spatial
predicate, so holes, multiparts and boundary rules remain those of the scalar
operation. Candidate positions are sorted back into right input order. Inner,
left, right, full, semi and anti joins preserve the same row order and unmatched
rows as the sequential predicate join. Duplicate geometries retain separate row
positions. Null and empty geometries have no envelope and cannot match these
predicates. Invalid nongeometry operands remain candidates so the exact
predicate retains its error and SQL null behavior.

The index captures one statement's input snapshot and is discarded after that
execution. It needs no persisted format change. Database transactions and
recovery continue to select the source snapshot; this optimization does not
introduce a new persistent index declaration. Cancellation and statement
buffering limits follow the ordinary predicate join contracts. EXPLAIN marks
the selected implementation as `spatial envelope join`.

`SqlSpatialJoinTests` compares all six join kinds with an unpruned predicate
join. Seeded point samples are also checked against independent arithmetic for
a rectangular polygon with a rectangular hole, including strict containment
and boundary-inclusive intersection.
