# Empty query source forms

SELECT-01 in the technical specification covers `SELECT ... FROM`, `FROM ... SELECT`, and `FROM` with an implicit `SELECT *`. A source-free projection has one implicit input row, which a false filter removes.

`SqlSourceFormTests.SourceFormsProduceRows` exercises the specification's populated VALUES examples. `EmptySourceSchema` checks all three source forms against the same empty, declared two-column table, including names, order, and types through `DESCRIBE`. `EmptySourceFreeSchema` checks the empty source-free result and its integer `answer` metadata. These checks establish the result and schema for these examples, not all expressions or source kinds.
