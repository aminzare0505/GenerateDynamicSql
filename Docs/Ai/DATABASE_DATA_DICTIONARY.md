# Cumulative Data Dictionary

Last updated: 2026-12-19

## JOIN Usage Analysis Database Impact

JOIN Usage Analysis (including SELECT, INSERT ... SELECT, UPDATE, and DELETE
JOIN analysis, query scopes/offsets, predicates/fragments, parameters,
function-call SET clause metadata, table-variable DML targets, and analysis
status metadata) is a pure in-memory ScriptDom AST analysis feature. It does
not create, read, write, or migrate any database objects. It does not execute
SQL, store analysis results, and does not use database migrations.

**No database changes are required for this feature.**

Affected database objects: none.

| Object type | Object name | Columns / changes |
| --- | --- | --- |
| None | None | None |

No tables, views, stored procedures, functions, indexes, constraints, or other
database objects were added, modified, or removed by this task.
