# JOIN Usage Analysis — Operator / Developer Guide

Last updated: 2026-12-19

This guide explains how to invoke the analyzer and interpret its results. The
formal generator-facing readiness contract is
`Docs/Ai/ANALYSIS_MODEL_CODE_GENERATION_CONTRACT.md`.

## How to Invoke

Parse the SQL with ScriptDom and pass the parsed fragment to the pipeline:

```csharp
var parser = new TSql160Parser(initialQuotedIdentifiers: true);

using var reader = new StringReader(sql);
var fragment = parser.Parse(reader, out var errors);

if (errors.Count > 0)
{
    // Handle parse errors; the analyzer expects a parsed AST.
}

var pipeline = new SqlJoinAnalysisPipeline();
var result = pipeline.Analyze(fragment);
```

`result` contains:

- `result.Analysis` — `SqlJoinUsageAnalysisResult` with:
  - `Joins` (`SqlJoinInfo` entries)
  - `DataModifications` (`SqlDataModificationInfo` entries for UPDATE/DELETE)
  - `QueryScopes` (`SqlQueryScopeInfo` entries)
  - `Predicates` (`SqlPredicateInfo` entries)
  - `Fragments` (`SqlQueryFragmentInfo` entries)
  - `Parameters` (`SqlParameterAnalysisInfo` entries)
- `result.Report` — `SqlJoinReport` with consolidated `SqlJoinReportEntry`
  entries plus computed lists:
  - `JoinCount`
  - `PotentialRemovalCandidates`
  - `JoinsRequiringManualReview`

You can also call `new SqlJoinUsageAnalyzer().Analyze(fragment)` directly if you
only need the analysis. `SqlJoinReportBuilder.Build(analysis)` creates the report
from an existing analysis. Reports depend on the analysis model; the analysis
model does not depend on report entries.

## Interpreting Analysis Results

### JOIN entries (`result.Analysis.Joins`)

For each JOIN entry, check:

- `TableName`, `Alias`, `TableIdentifiers`, `JoinType` identify what was
  joined. `TableIdentifiers` preserves written identifiers where available
  (schema-qualified for named/table-valued-function sources, variable name for
  table variables, alias for derived tables; may be empty for some `Other`
  sources).
- `ScopeId` identifies the containing query scope.
- `TableSourceKind` identifies the joined source (`NamedTable`, `DerivedTable`,
  `TableValuedFunction`, `TableVariable`, `OpenJson`, `Pivot`, `Unpivot`,
  `Other`).
- `StatementKind` identifies the containing statement (`Select`, `Insert`,
  `Update`, `Delete`, `Merge`). Joins inside nested subqueries or derived tables
  inherit the containing statement kind.
- `AnalysisStatus` / `AnalysisConfidence` describe reliability for this JOIN:
  - unqualified own reference → `Ambiguous`/`Low`;
  - MERGE statement → `RequiresManualReview`/`Low`;
  - non-named/non-derived source or derived table → `PartiallyAnalyzed`/`Medium`;
  - otherwise → `FullyAnalyzed`/`High`.
- Clause flags show where the JOIN was referenced:
  `IsUsedInSelect`, `IsUsedInWhere`, `IsUsedInOtherJoin`,
  `IsUsedInGroupBy`, `IsUsedInHaving`, `IsUsedInOrderBy`, `IsUsedInSet`.
- `IsUsed` is true if any clause flag is true, or if `IsDmlTarget` is true.
- `IsDmlTarget` is true when the JOIN is the target of an UPDATE or DELETE.
- `DmlTargetTableName` and `DmlTargetAlias` carry the containing DML target
  context for UPDATE/DELETE joins; they are null for SELECT joins.
- `HasUnqualifiedColumnReferences` is an ambiguity signal: the analyzed clauses
  contain single-part column references that cannot be attributed by qualifier.
  It does not mark the JOIN as used, but it contributes to
  `RequiresManualReview` for otherwise unused JOINs.
- `IsPotentialRemovalCandidate` is `true` when `IsUsed` is false. Treat it as a
  **flag for review**, not permission to delete the JOIN.
- `RequiresManualReview` is true for unused JOINs in UPDATE or DELETE
  statements, when the JOIN lacks an ON condition, can multiply or filter rows,
  involves derived tables, the analyzed clauses contain unqualified column
  references, or occur with DISTINCT, aggregates, or TOP. In practice most
  unused JOINs require review.
- `HasJoinCondition` reports whether an ON condition exists.
- `CanMultiplyRows` and `CanFilterLeftRows` describe the JOIN type's row-set
  impact.
- `QueryUsesDistinct`, `QueryUsesAggregates`, `QueryUsesTop` describe the query
  shape. On an UPDATE/DELETE scope itself, only `QueryUsesTop` is populated;
  distinct/aggregates are false for that DML scope, while nested SELECT scopes
  compute their own shape flags. Aggregate detection scans the root query
  specification for a fixed aggregate-name set, excludes windowed calls
  (`OVER (...)`), and ignores nested query scopes.
- `IsDerivedTable`, `IsCorrelatedDerivedTable`,
  `ReferencedOuterAliases`, and `CorrelationAnalysisPerformed` describe derived
  table correlation.

### UPDATE/DELETE metadata (`result.Analysis.DataModifications`)

For UPDATE/DELETE statements, `DataModifications` contains one
`SqlDataModificationInfo` per statement (including direct
`UpdateSpecification`/`DeleteSpecification` fragments):

- `ScopeId` — scope of the statement itself
- `StatementKind` (`Update` or `Delete`)
- `TargetTableName`, `TargetAlias`, `TargetIdentifiers` (written identifiers),
  `TargetSourceKind` (`NamedTable`, `TableVariable`, or `Unknown`)
- `IsTargetAliasResolved` — true when a single-part named target alias was
  resolved to a named table alias in `FROM`
- `HasFromClause`, `HasWhereClause`, `HasTopClause`, `HasSetClause`
- `SetClauseColumns` — SET target columns in source order: assignment columns
  and, for `FunctionCallSetClause` (for example XML `.modify()`),
  call-target identifiers as written (for example `p.Notes`), not the method
  name
- `HasFunctionCallSetClauses` — true when a function-call SET clause is
  present; these clauses are preserved conservatively and mark the scope
  `PartiallyAnalyzed`
- `HasUnresolvedSetClauseColumns` — true when a function-call SET clause had
  no multi-part identifier call target or no identifiers; those columns are
  absent and the clause requires manual handling
- `FromJoinCount` / `HasFromJoins` — JOINs in the statement's own FROM clause
  (subquery/derived-table joins are in `Analysis.Joins`, not counted here)

Table-variable targets (`UPDATE @t ...`, `DELETE FROM @t`, `DELETE @t`) have
`TargetTableName = "@t"` and `TargetIdentifiers = ["@t"]`,
`TargetSourceKind = TableVariable`, and `IsTargetAliasResolved = false`; the
scope is `PartiallyAnalyzed` and its `Tables` contains the table variable.

### Query scopes (`result.Analysis.QueryScopes`)

Each `SqlQueryScopeInfo` contains:

- `ScopeId`, `ParentScopeId`, `ChildScopeIds`, `HasChildScopes` — scope tree.
  CTE bodies and UNION branches are separate root scopes.
- `QueryKind` (`Select`, `Update`, `Delete` currently; `Insert`/`Merge` reserved)
  and `StatementKind` inherited from the containing statement.
- `StartOffset` / `FragmentLength` — offsets of the scope's root specification
  (`QuerySpecification`, `UpdateSpecification`, or `DeleteSpecification`) in
  the analyzed script; not an enclosing statement/CTE/UNION wrapper.
- `Tables` (`SqlScopeTableInfo`: `TableName`, `TableIdentifiers`, `Alias`,
  `IsDerivedTable`, `SourceKind`) — sources declared in this scope, excluding
  nested scope tables. DML targets are added when not already in `FROM`.
  `TableIdentifiers` preserves written identifiers where available (named and
  schema-object table-valued-function identifiers, `@t` for table variables,
  alias for derived tables; may be empty for some `Other` sources).
- `Aliases` — exposed names for this scope.
- `OuterReferencedAliases` — enclosing-scope qualifiers **directly referenced
  in this scope's own fragments** that are not shadowed by local aliases.
  References inside nested scopes belong to the child scope and are not
  propagated transitively; a scope may directly reference aliases from any
  enclosing ancestor (parent or grandparent). Sorted case-insensitively and
  case-insensitively de-duplicated.
- `AnalysisStatus` / `AnalysisConfidence`: unsupported → partial/unsupported;
  unqualified ambiguity → `Ambiguous`/`Low`; manual review or MERGE →
  `RequiresManualReview`/`Low`; nested subqueries/comma joins/non-named
  sources/derived joins/function-call SET clauses/table-variable targets →
  `PartiallyAnalyzed`/`Medium`; otherwise `FullyAnalyzed`/`High`.
- `QueryUsesDistinct`, `QueryUsesAggregates`, `QueryUsesTop`.

### Predicates and fragments (`Predicates`, `Fragments`)

- WHERE, HAVING, and JOIN ON predicates form trees via `ParentPredicateId` and
  logical groups (`LogicalOperator.And/Or/Not`, `IsNegated` for NOT).
- Leaf `PredicateType` values: `Comparison`, `IsNull`, `Like`, `In`, `Exists`,
  `SubqueryComparison`, `Between`, `FullText`, `Other`.
- Each predicate references a `SqlQueryFragmentInfo` with `FragmentId`,
  `ScopeId`, `Clause`, `Text`, `StartOffset`, `FragmentLength`,
  `ReferencedColumns`, `ReferencedParameters`,
  `HasUnqualifiedColumnReferences`, `CanBecomeOptional`, `AnalysisStatus`
  (`FullyAnalyzed`/`PartiallyAnalyzed`/`Ambiguous`/`RequiresManualReview`), and
  `AnalysisConfidence`.
- Fragments do not descend into nested query scopes; direct references only.
  A fragment containing a subquery is `PartiallyAnalyzed`/`Medium`. An
  `Other` leaf predicate is conservatively `RequiresManualReview`/`Low`
  (unqualified columns take precedence as `Ambiguous`/`Low`).
- `CanBecomeOptional` is a conservative signal for an OR group where one side
  is a direct non-negated `@p IS NULL` check (not `@p IS NOT NULL`,
  `NULL = @p`, or `@p = NULL`) and both sides reference the same parameter.
  Only the parameter matched by the null-check side gets
  `CanMakePredicateOptional = true`; unrelated parameters referenced by the
  other side do not. An ancestor `NOT` suppresses the signal for groups
  beneath it. It is not an instruction to remove SQL.

### Parameters (`result.Analysis.Parameters`)

Each `SqlParameterAnalysisInfo` contains:

- `Name`, `Kind` (`ProcedureParameter`, `LocalVariable`, `TableVariable`,
  `ReferenceOnly`), `IsDeclared`
- `DataType`, `Length`/`IsMaxLength` (MAX → `Length = -1`, `IsMaxLength = true`),
  `Precision`, `Scale`, `DefaultValue`, `IsOutput`, `IsNullable`
- `Usages` (`ScopeId`, `Clause`, `PredicateId`, `FragmentId`, offsets).
  Non-predicate usages include SELECT, SET assignment right-hand sides,
  function-call SET mutator arguments, GROUP BY, ORDER BY, TOP, window, FROM
  source expressions, and table-variable DML targets (`Clause = Other` for
  targets, with no predicate/fragment IDs).
- `DependentPredicateIds`, `DependentFragmentIds`
- `CanMakePredicateOptional` (candidate signal only; never authorization to
  remove a predicate)

## Interpreting Report Results

`result.Report` mirrors `result.Analysis.Joins` one-to-one:

- `Report.JoinCount` equals `Analysis.Joins.Count`.
- Each report entry carries the same table name, alias, `TableIdentifiers`,
  type, usage flags, statement and DML metadata, scope association, source
  kind, analysis status/confidence, unqualified-column ambiguity flag, and
  derived/correlation fields as its analysis entry.
- `PotentialRemovalCandidates` is the set with
  `IsPotentialRemovalCandidate == true`.
- `JoinsRequiringManualReview` is the set with `RequiresManualReview == true`.
- `Analysis.PotentiallyUnusedJoins` selects the same `!IsUsed` set as
  `Report.PotentialRemovalCandidates`.

`Analysis.DataModifications`, `QueryScopes`, `Predicates`, `Fragments`, and
`Parameters` are statement/scope-oriented and are intentionally not mirrored in
the join-centric report.

Example expected outcomes:

- Schema-qualified same-name tables: `archive.Categories.Id` marks the
  `archive.Categories` JOIN used; `dbo.Categories` remains unused and requires
  manual review.
- Aliased same-name tables: with `dc` and `ac`, `ac.Id` marks only `ac` used;
  `dc` is unused and requires manual review.
- A JOIN whose own ON condition references its own table does not become used
  solely for that reason. References from other JOIN conditions set
  `IsUsedInOtherJoin`. An unqualified reference in its own ON condition sets
  `HasUnqualifiedColumnReferences` and marks the JOIN/scope `Ambiguous`.
- UPDATE with a joined table referenced in a SET right-hand side:
  `IsUsedInSet` and `IsUsed` are true.
- UPDATE with a joined table referenced only in its own ON condition: the JOIN
  is unused, is a potential removal candidate, and requires manual review.
- DELETE using a JOIN to filter target rows: references in WHERE set
  `IsUsedInWhere`; an unused joined table requires manual review.
- UPDATE/DELETE whose target is the joined table: the JOIN has
  `IsDmlTarget = true` and is used.
- A correlated EXISTS subquery creates a child `Select` scope whose
  `ParentScopeId` is the outer scope and whose `OuterReferencedAliases` lists
  referenced outer aliases; the outer EXISTS fragment is `PartiallyAnalyzed`.
- `(@Name IS NULL OR p.Name = @Name)` produces an OR logical group with
  `CanBecomeOptional = true`, and `@Name` gets
  `CanMakePredicateOptional = true`.

## UPDATE/DELETE Example

```sql
UPDATE p
SET p.Price = c.PriceMultiplier * p.Price
FROM dbo.Products p
INNER JOIN dbo.Categories c ON c.Id = p.CategoryId
WHERE p.IsActive = 1;
```

Expected analysis for the `Categories`/`c` JOIN:

- `StatementKind = Update`, `ScopeId` = UPDATE scope
- `IsUsedInSet = true`
- `IsUsed = true`, `IsPotentialRemovalCandidate = false`
- `IsDmlTarget = false`
- `DmlTargetTableName = "Products"`, `DmlTargetAlias = "p"`
- `TableSourceKind = NamedTable`, `AnalysisStatus = FullyAnalyzed`

Expected `DataModifications[0]`:

- `ScopeId` = UPDATE scope, `StatementKind = Update`
- `TargetTableName = "Products"`, `TargetAlias = "p"`,
  `TargetIdentifiers = ["p"]`, `TargetSourceKind = NamedTable`,
  `IsTargetAliasResolved = true`
- `HasFromClause = true`, `HasWhereClause = true`
- `SetClauseColumns = ["p.Price"]`,
  `HasFunctionCallSetClauses = false`,
  `HasUnresolvedSetClauseColumns = false`
- `FromJoinCount = 1`

If the SET clause is changed to `SET p.Price = p.Price * 1.10`, the `c` JOIN is
unused (`IsUsed = false`), is a potential removal candidate, and requires manual
review because removing it could change which rows are updated.

### Function-call SET and table-variable examples

```sql
UPDATE p
SET p.Price = c.PriceMultiplier * p.Price,
    p.Notes.modify('replace value of (/x/text())[1] with "y"')
FROM dbo.Products p
INNER JOIN dbo.Categories c ON c.Id = p.CategoryId
WHERE p.IsActive = 1;
```

- `DataModifications[0].SetClauseColumns = ["p.Price", "p.Notes"]`,
  `HasFunctionCallSetClauses = true`,
  `HasUnresolvedSetClauseColumns = false`.
- The argument expressions of function-call SET clauses count as
  `IsUsedInSet` JOIN usage and `Clause = Set` parameter usage; the method name
  and call-target are not JOIN usage.
- The UPDATE scope becomes `PartiallyAnalyzed`/`Medium`. Preserve the exact
  mutator syntax; do not treat it as a simple assignment.

```sql
DECLARE @t TABLE (Id INT, Name NVARCHAR(100));
UPDATE @t SET Name = N'x';
DELETE FROM @t;
```

- Each DML entry has `TargetTableName = "@t"`,
  `TargetIdentifiers = ["@t"]`, `TargetSourceKind = TableVariable`,
  `IsTargetAliasResolved = false`.
- `@t` appears as a `TableVariable` parameter, each DML scope `Tables` contains
  the table variable once, target usages are recorded under
  `Clause = Other`, and each scope is `PartiallyAnalyzed`/`Medium`.
- Table-variable column schemas are not modeled; preserve declarations and
  column references verbatim.

## Developer Guide

### Add a new SQL clause

1. Add a `SqlAnalysisClause` value and XML documentation.
2. Identify the ScriptDom AST member on the relevant specification.
3. In `SqlJoinUsageAnalyzer.AnalyzeQuery`/`AnalyzeDataModification`, pass the
   clause fragment to `ColumnUsageVisitor` analyses for JOIN usage (add a new
   usage flag and `JoinUsageClause` value if it should be independently tracked).
4. Pass the clause to `CollectParameterUsages` for parameter usage collection.
5. If the clause contains boolean predicates, call `SqlPredicateAnalyzer` with
   the new clause.
6. Add it to `SqlJoinInfo`, its `IsUsed` formula, `SqlJoinReportEntry`,
   `SqlJoinReportBuilder`, and `RequiresManualReview` if relevant.
7. Update documentation and add a diagnostic scenario.

### Add a new usage category

1. Add a documented `JoinUsageClause` (internal) and corresponding
   `IsUsedIn...` property on `SqlJoinInfo`.
2. Include it in `SqlJoinInfo.IsUsed` and mirror it on `SqlJoinReportEntry` and
   `SqlJoinReportBuilder`.
3. Decide whether it contributes to `RequiresManualReview` (conservative rule:
   document if not).
4. Traverse the relevant fragment through `ColumnUsageVisitor` in
   `AnalyzeFromClause` with the new clause.
5. Add diagnostics covering usage and non-usage, and update
   `JOIN_USAGE_ANALYSIS.md`, this guide, and `CHANGELOG.md`.

### Extend an AST visitor

- ScriptDom only dispatches `ExplicitVisit` to the concrete node type; base-type
  overrides are not invoked for concrete derived types. Add an override for
  every concrete `TableReference`/`TSqlFragment` type to recognize.
- Use the installed ScriptDom assembly (`180.154.0`) to verify property names
  and inheritance before coding.
- Stop traversal at nested query boundaries (`QuerySpecification`,
  `QueryDerivedTable`, `ScalarSubquery`) when collecting scope-local data.
- Keep visitors focused (table sources, aliases, outer references, parameter
  usage, fragment references) and avoid duplicating analysis logic.

### Introduce a new query scope

1. Register the scope through `SqlAnalysisModelCollector.RegisterScope` with
   parent ID, query kind, statement kind, tables, aliases, shape flags, and
   root specification `StartOffset`/`FragmentLength`.
2. Collect scope-local tables with `ScopeTableCollectorVisitor` and aliases
   with `SqlTableAliasCollectorVisitor`; do not descend into nested queries.
3. Compute outer references with `ScopeOuterReferenceVisitor` when applicable.
4. Push the scope's alias set and `ScopeId` onto analyzer stacks while
   analyzing the scope, and pop in `finally`.
5. Record status signals via `RecordScopeAmbiguity`, `RecordScopePartial`,
   `RecordScopeRequiresManualReview`, or `RecordScopeUnsupported`.
6. Ensure child scopes register with the parent and avoid duplicate analysis.

### Add a diagnostic scenario

- Follow the project rules: do not create/modify/delete or run test-project
  tests or test files; do not touch existing diagnostic runners or baseline
  outputs.
- Use a temporary harness outside the repository (or a separate diagnostic
  directory per the project rules) that references the built
  `GenerateDynamicSql` assembly.
- Record SQL, parse status, scope/table/JOIN findings, predicate/parameter
  metadata, usage flags, manual review status, and known limitations in a
  diagnostic document such as `Docs/Ai/DML_JOIN_DIAGNOSTICS.md` (or a new
  separate diagnostic file with independent output directory).
- Never modify database objects or execute SQL against a database.

## Investigating Unexpected Results

1. Inspect `QueryScopes` first: confirm scope boundaries, `ParentScopeId`,
   `OuterReferencedAliases`, `Tables`, and `Aliases`.
2. Check `AnalysisStatus`/`AnalysisConfidence` on the scope and JOIN. An
   `Ambiguous` status points to unqualified columns; `PartiallyAnalyzed` points
   to subqueries, derived tables, comma/parenthesized joins, or non-named
   sources.
3. Print the clause flags (`IsUsedInSelect`, `IsUsedInWhere`, `IsUsedInSet`,
   `IsUsedInOtherJoin`, etc.) and `IsDmlTarget` to see where usage was
   attributed.
4. Verify qualifier rules:
   - An aliased table only matches its alias, not the base table name.
   - An unaliased schema-qualified table matches according to collected
     schema-qualified identifiers.
5. Check nested query scopes for alias shadowing. Inner aliases must not mark
   outer JOINs used; references from subqueries to outer aliases may.
6. For UPDATE/DELETE, verify whether the reference is in SET RHS or
   function-call SET arguments, WHERE, another JOIN's ON, or the DML target.
   Check `TargetSourceKind`, `TargetIdentifiers`, `HasFunctionCallSetClauses`,
   and `HasUnresolvedSetClauseColumns` on `DataModifications`.
7. If `HasUnqualifiedColumnReferences` is true, inspect unqualified references
   manually; the analyzer does not resolve them.
8. For derived tables, inspect `IsCorrelatedDerivedTable` and
   `ReferencedOuterAliases`.
9. Inspect `Predicates`/`Fragments` for clause attribution, nested-subquery
   partial status, `Other` leaf manual-review status, and optional-predicate
   signals.
10. Inspect `Parameters` for declaration metadata and predicate/fragment
    dependencies, including function-call SET and table-variable target
    usages.
11. Confirm whether the query has unqualified `SELECT *` (marks all root-scope
    JOINs used in SELECT).
12. Check scope `StartOffset`/`FragmentLength` for root specification spans,
    and `OuterReferencedAliases` for direct-only outer references (no
    transitive propagation).
13. Look for documented limitations: MERGE, INSERT targets, OUTPUT, comma and
    parenthesized joins, dynamic SQL, CTE lineage, function-call mutator
    semantics, table-variable schemas, and non-named/non-table-variable DML
    target forms.

## Diagnostic Logging

The JOIN analysis library has no runtime diagnostic logging configuration.
Temporary debug `Console.WriteLine` output was removed from the analyzer.
For investigation, use a debugger breakpoint or inspect/log the returned
`SqlJoinAnalysisPipelineResult` from your own caller.

Diagnostic scenarios and observed results are recorded separately in
`Docs/Ai/DML_JOIN_DIAGNOSTICS.md`. They are not formal tests and do not modify
test-project files.

## What the Analyzer Does Not Guarantee

- It does not prove a JOIN is safe to remove. `IsPotentialRemovalCandidate`
  means only that no usage was detected; `RequiresManualReview` exists because
  row multiplication/filtering, DML semantics, and query shape can change
  results. All unused JOINs in UPDATE/DELETE require manual review.
- It does not remove or rewrite JOINs, predicates, or SQL fragments.
- It does not resolve unqualified columns, column lineage, CTE column mappings,
  dynamic SQL strings, or `OUTPUT` clauses.
- It does not analyze comma-separated joins as JOIN entries, does not emit
  outer joins against parenthesized join groups as JOIN entries, and does not
  fully model all table-reference constructs.
- It does not fully analyze MERGE; only nested query specifications are
  analyzed and marked for manual review.
- It does not model INSERT target/column metadata.
- It does not model function-call SET mutator semantics (only conservative
  call-target columns/flags and argument JOIN/parameter usage), table-variable
  body column schemas, DML target forms beyond named tables and table
  variables, or MERGE target/action metadata.
- It does not resolve case-sensitive collation rules or all aggregate function
  forms.
- It does not execute SQL or alter the database.

See `Docs/Ai/ANALYSIS_MODEL_CODE_GENERATION_CONTRACT.md` for the complete
implemented-vs-deferred contract and required generator checks.
