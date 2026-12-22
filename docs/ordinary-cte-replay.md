# Ordinary CTE execution evidence

Default and `MATERIALIZED` definitions share their rows within one execution. With `NOT MATERIALIZED`, pure inputs may stream independently. The binder shares an ordinary definition when it recognizes a volatile call or an application table source. A shared result buffers the full input on first use, so an outer `LIMIT` may still evaluate every input row.

SqlVolatileCteTests exercises explicit hints with nextval and UNION ALL, nested lexical shadowing, and rejection of an alias heading wider than its projection. Existing SqlSequenceExpressionTests.CommonTableExpression covers default volatile reuse through a join. SqlMaterializationTests covers replay lifetime, streaming limits, cancellation and independent consumers.

The authoritative WITH clause materialization documentation (chapter 9 review, accessed 2026-12-18) describes ordinary CTEs as scoped views and materialization as evaluating a definition once and reusing its stored result. The implementation preserves this behavior for explicit materialization and its default replay policy.
