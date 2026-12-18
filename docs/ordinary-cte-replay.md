# Ordinary CTE execution evidence

Ordinary definitions already pass through SqlScope.Definition and Materialize. Default and MATERIALIZED definitions share their evaluated rows within one execution; NOT MATERIALIZED exposes the input stream for each reference. No production change was required.

SqlVolatileCteTests exercises explicit hints with nextval and UNION ALL, nested lexical shadowing, and rejection of an alias heading wider than its projection. Existing SqlSequenceExpressionTests.CommonTableExpression covers default volatile reuse through a join. SqlMaterializationTests covers replay lifetime, streaming limits, cancellation and independent consumers.

The authoritative WITH clause materialization documentation (chapter 9 review, accessed 2026-12-18) describes ordinary CTEs as scoped views and materialization as evaluating a definition once and reusing its stored result. The implementation preserves this behavior for explicit materialization and its default replay policy.
