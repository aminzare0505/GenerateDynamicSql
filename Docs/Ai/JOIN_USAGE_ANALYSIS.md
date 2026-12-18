# JOIN Usage Analysis — Technical Documentation

Last updated: 2026-12-16

## Purpose and Scope

JOIN Usage Analysis inspects a ScriptDom `TSqlFragment` and records, for each JOIN,
which clauses reference the joined table and whether the JOIN is a candidate for
manual review. It is an **analysis-only** feature: it never removes or rewrites
JOINs and never executes SQL.

Related source files:

- `GenerateDynamicSql/Analysis/Join/SqlJoinUsageAnalyzer.cs`
- `GenerateDynamicSql/Analysis/Join/SqlTableAliasCollectorVisitor.cs`
- `GenerateDynamicSql/Analysis/Join/SqlDerivedTableDependencyAnalyzer.cs`
- `GenerateDynamicSql/Models/Join/SqlJoinInfo.cs`
- `GenerateDynamicSql/Models/Join/SqlJoinType.cs`
- `GenerateDynamicSql/Models/Join/SqlJoinReport.cs`
- `GenerateDynamicSql/Models/Join/SqlJoinReportEntry.cs`
- `GenerateDynamicSql/Models/Join/SqlDerivedTableDependencyInfo.cs`
- `GenerateDynamicSql/Models/Results/Join/SqlJoinUsageAnalysisResult.cs`
- `GenerateDynamicSql/Models/Results/Join/SqlJoinAnalysisPipelineResult.cs`
- `GenerateDynamicSql/Builders/SqlJoinReportBuilder.cs`
- `GenerateDynamicSql/Pipelines/SqlJoinAnalysisPipeline.cs`

## Architecture and Data Flow

1. `SqlJoinAnalysisPipeline.Analyze(TSqlFragment)` calls
   `SqlJoinUsageAnalyzer.Analyze(fragment)` and then
   `SqlJoinReportBuilder.Build(analysis)`.
2. `SqlJoinUsageAnalyzer` runs the private `JoinQueryVisitor` over the AST.
   Each visited `QuerySpecification` is analyzed as its own query scope.
3. For each `QuerySpecification`, `SqlTableAliasCollectorVisitor` collects the
   exposed names in that query's `FROM` clause.
4. `JoinCollectorVisitor` collects `QualifiedJoin` and `UnqualifiedJoin` nodes
   from the query's `FromClause`. It does not descend into `QueryDerivedTable`
   inner queries or nested `QuerySpecification` nodes; those are analyzed as
   their own scopes by the outer traversal.
5. For each collected JOIN, the analyzer inspects `SecondTableReference`:
   - `NamedTableReference` provides the table name, alias and identifier parts.
   - `QueryDerivedTable` provides the derived table alias and triggers
     correlation analysis with `SqlDerivedTableDependencyAnalyzer`.
   - Other table-reference node types are currently skipped.
6. `ColumnUsageVisitor` traverses the query's `SELECT`, `WHERE`, `GROUP BY`,
   `HAVING`, `ORDER BY`, and the `ON` conditions of *other* JOINs, recording
   clause-specific usage flags on `SqlJoinInfo`.
7. `SqlJoinUsageAnalysisResult` holds the `SqlJoinInfo` entries.
   `SqlJoinReportBuilder` maps every `SqlJoinInfo` to a `SqlJoinReportEntry` in
   the same order (one-to-one), and `SqlJoinReport` exposes computed counts and
   candidate/review lists.

## Query Scopes and Alias Handling

- `JoinQueryVisitor` maintains a stack of alias sets, one per enclosing
  `QuerySpecification`. The aliases visible to a query are the union of the
  current query's local aliases and all enclosing scopes. That visible set is
  passed to derived-table correlation analysis.
- `ColumnUsageVisitor` maintains its own stack of nested query alias sets.
  When visiting a nested `QuerySpecification`, it pushes the nested query's
  local aliases. A reference is rejected as a target for the root JOIN if any
  active nested scope defines the same qualifier (shadowing). This preserves
  multi-level shadowing: an inner alias with the same name as an outer JOIN
  alias does not attribute columns to the outer JOIN.
- `SqlTableAliasCollectorVisitor` collects:
  - the alias only, when a named or derived table has an explicit alias;
  - the base table name and the fully qualified dotted name, when a named table
    has no alias;
  - the derived table alias, without traversing the derived query.
- Comparisons are case-insensitive (`StringComparer.OrdinalIgnoreCase`),
  independent of database collation.

## Schema-Qualified Name Matching

`ColumnUsageVisitor.IsMatchingTable` applies these rules to the qualifier
identifiers (all column identifiers except the final column name):

1. If the JOIN target has an explicit alias, **only** that alias matches. The
   base table name and schema-qualified table name are not matched. This is
   required because T-SQL requires alias references once an alias is assigned,
   and it prevents a reference to an unaliased table with the same base name
   from being attributed to an aliased JOIN.
2. If the table is unaliased and the qualifier is a single identifier, it
   matches the base table name.
3. If the table is unaliased and the qualifier has multiple parts, it must match
   the corresponding suffix of the declared table identifiers (for example
   `archive.Categories` matches declared `archive.Categories` but not
   `dbo.Categories`).

Visibility is then checked against the root query's collected exposed names and
nested shadowing scopes. For example:

- Scenario A (`dbo.Categories` unaliased, `archive.Categories` unaliased):
  `archive.Categories.Id` matches only `archive.Categories`; `dbo.Categories`
  remains unused and is a potential removal candidate requiring manual review.
- Scenario B (`dbo.Categories AS dc`, `archive.Categories AS ac`): `ac` matches
  only `ac`; `dc` does not match and remains a potential removal candidate
  requiring manual review.

## JOIN Conditions

- A JOIN's **own** `ON` condition is deliberately not analyzed as usage of that
  JOIN. This avoids marking every JOIN as used merely because its own condition
  references its table; the condition would be removed together with the JOIN.
- References in the `ON` conditions of **other** JOINs are analyzed and set
  `IsUsedInOtherJoin`.
- Unqualified joins (`CROSS JOIN`, `CROSS APPLY`, `OUTER APPLY`) have no `ON`
  condition, so `HasJoinCondition` is false.

## Column Usage Classification

`ColumnUsageVisitor` sets one or more of these flags on `SqlJoinInfo`:

| Flag | Meaning |
| --- | --- |
| `IsUsedInSelect` | Qualifier referenced in the SELECT list (including scalar subqueries in the SELECT list), or unqualified `SELECT *` at the root query scope. |
| `IsUsedInWhere` | Qualifier referenced in the WHERE clause. |
| `IsUsedInOtherJoin` | Qualifier referenced in another JOIN's ON condition. |
| `IsUsedInGroupBy` | Qualifier referenced in GROUP BY. |
| `IsUsedInHaving` | Qualifier referenced in HAVING. |
| `IsUsedInOrderBy` | Qualifier referenced in ORDER BY. |
| `IsUsedElsewhere` | Reserved for usage outside the clause flags; currently never populated by the analyzer. |

`IsUsed` is the logical OR of all usage flags. A qualified reference requires
at least two identifier parts (`table.Column` or `schema.table.Column`).
Unqualified column references (`Column`) are currently ignored because the
analyzer does not resolve them to a table. Unqualified `SELECT *` at the root
query scope marks every JOIN as used in SELECT, because it expands all columns of
all sources in that scope.

## Derived Tables and Correlation

When `SecondTableReference` is `QueryDerivedTable`:

- `IsDerivedTable` is `true`.
- `CorrelationAnalysisPerformed` is `true` when the derived table has an alias
  (valid T-SQL derived tables require an alias).
- `SqlDerivedTableDependencyAnalyzer` visits the derived query and records
  qualifiers that resolve to aliases from the outer/current visible alias sets
  and are not defined in nested local scopes.
- `IsCorrelatedDerivedTable` is true when at least one such outer alias is
  referenced, and `ReferencedOuterAliases` contains the sorted referenced names.
- Correlation inspection currently derives the qualifier from the
  second-to-last identifier part, so alias and base-name references are detected;
  schema-qualified correlation matching is not as complete as column usage
  matching.
- Correlation metadata does not automatically set `IsUsed`; however derived
  table and correlation flags contribute to `RequiresManualReview`.

## Usage, Removal Candidate, and Manual Review Meanings

- `IsUsed`: at least one usage flag is true.
- `IsPotentialRemovalCandidate`: defined as `!IsUsed`. This is a **candidate
  signal only** and does not guarantee that removing the JOIN preserves results.
- `RequiresManualReview`: conservative guard for unused JOINs. It is true when
  `!IsUsed` and any of the following hold:
  - the JOIN has no ON condition;
  - the JOIN can multiply rows;
  - the JOIN can filter left rows;
  - the target is a derived table or correlated derived table;
  - the query uses `DISTINCT`, aggregates, or `TOP`.

`CanMultiplyRows` is true for all currently known JOIN types (Inner, Left,
Right, Full, Cross, CrossApply, OuterApply). `CanFilterLeftRows` is true for
Inner, Right, Cross, and CrossApply. `QueryUsesAggregates` currently checks for
top-level aggregate function calls in SELECT scalar expressions for
`COUNT`, `SUM`, `AVG`, `MIN`, and `MAX`.

## Analysis and Report Consistency

`SqlJoinReportBuilder` copies every field from `SqlJoinInfo` to
`SqlJoinReportEntry` one-to-one, including table name, alias, JOIN type, all
usage flags, row/filter/query-shape flags, and derived-table/correlation data.
Computed properties (`IsUsed`, `IsPotentialRemovalCandidate`,
`RequiresManualReview`) use identical formulas on both models. Therefore
`Analysis.Joins.Count == Report.JoinCount`, and per-JOIN data matches between the
two outputs. `SqlJoinReport.PotentialRemovalCandidates` and
`SqlJoinUsageAnalysisResult.PotentiallyUnusedJoins` select the same set
(`!IsUsed`).

## Known Limitations and Ambiguous Scenarios

- Only `NamedTableReference` and `QueryDerivedTable` as the JOIN's second table
  reference are analyzed. Table variables, table-valued functions, `OPENJSON`,
  `OPENROWSET`, `PIVOT`/`UNPIVOT`, and other table-reference node types are
  skipped.
- Parenthesized join groups (`JoinParenthesisTableReference`) are not fully
  modeled as a single JOIN target.
- Unqualified column references cannot be attributed to a table and are ignored;
  this can produce false unused candidates in queries that rely on unqualified
  columns. Unqualified `SELECT *` is handled conservatively at root scope.
- Aggregate detection only inspects top-level SELECT scalar expressions and a
  fixed function-name set; nested aggregates such as `SUM(x) + 1`, `HAVING`
  aggregates, or other aggregate functions may leave `QueryUsesAggregates`
  false.
- Multi-part database/server-qualified references are matched by identifier
  suffix, but visibility relies on the exact collected qualified form; some
  shortened qualifiers may not be recognized.
- Dynamic SQL strings, CTE column mappings, `UPDATE`/`DELETE`/`MERGE` joins, and
  column lineage are not analyzed.
- Each JOIN re-traverses the query's clause fragments with its own
  `ColumnUsageVisitor`; this is intentional for correctness in the current
  design and has not been replaced with a single-pass collector.
- Comparisons are case-insensitive and do not model case-sensitive collations.
- No automatic JOIN removal is implemented or intended in this feature.
