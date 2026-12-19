# Changelog

## 2026-12-18 — Reusable analysis model and broader SQL construct coverage

This entry records the Priority 3/4 expansion on top of the earlier
UPDATE/DELETE JOIN analysis entry below; where limitations differ, this entry
is current.

### Findings

- The analysis result only exposed JOIN and UPDATE/DELETE entries, so future
  Dynamic SQL/C# generators would need to reparse SQL to find scopes,
  predicates/fragments, parameters, and nested-scope relationships.
- The table/alias collectors handled only a subset of ScriptDom table-reference
  types, and `ExplicitVisit(BaseType)` overrides were verified not to be called
  for concrete derived types in the installed ScriptDom `180.154.0`.
- Nested scalar subqueries could leak aliases into outer alias collection,
  confusing outer scope ownership.
- Unqualified columns in a JOIN's own ON condition were not surfaced as an
  ambiguity signal.
- Aggregate detection only inspected direct top-level SELECT scalar calls.
- Constructs such as comma joins, parenthesized joins, non-named table sources,
  MERGE, and parameters lacked explicit status/manual-review modeling and
  documentation.

### Changes

- Added reusable analysis model types (all independent of
  `SqlJoinReportEntry`):
  - `SqlAnalysisStatus`, `SqlAnalysisConfidence`, `SqlAnalysisClause`,
    `SqlLogicalOperator`, `SqlPredicateType`, `SqlTableSourceKind`,
    `SqlQueryScopeKind`, `SqlParameterKind`
  - `SqlQueryScopeInfo`, `SqlScopeTableInfo`, `SqlQueryFragmentInfo`,
    `SqlPredicateInfo`, `SqlParameterAnalysisInfo`, `SqlParameterUsageInfo`
- Extended `SqlJoinUsageAnalysisResult` with `QueryScopes`, `Predicates`,
  `Fragments`, and `Parameters`.
- Extended `SqlJoinInfo`/`SqlJoinReportEntry`/`SqlJoinReportBuilder` with
  `ScopeId`, `TableSourceKind`, `AnalysisStatus`, and `AnalysisConfidence`;
  extended `SqlDataModificationInfo` with `ScopeId`.
- Added `SqlAnalysisModelCollector`, `SqlScopeStructureVisitor`,
  `SqlPredicateAnalyzer`, and `FragmentReferenceCollector`:
  - query/DML scope registration with parent/child linkage, tables, aliases,
    outer referenced aliases, query-shape flags, and status/confidence;
  - scope-local table-source collection for named tables, derived tables,
    table variables, table-valued/built-in/global/method functions, OPENJSON,
    PIVOT/UNPIVOT, OPENXML/OPENROWSET/OPENQUERY/FullText/Semantic/AdHoc/
    ChangeTable/OUTPUT/PREDICT/vector/AI sources, and parenthesized/ODBC joins;
  - predicate trees for AND/OR/NOT and leaf predicate types (`Comparison`,
    `IsNull`, `Like`, `In`, `Exists`, `SubqueryComparison`, `Between`,
    `FullText`, `Other`), each with generated fragment text, offsets,
    referenced columns/parameters, ambiguity, optionality, and status;
  - conservative optional predicate pattern detection
    (`(@p IS NULL OR <predicate using @p>)`, not `NULL = @p`, `@p = NULL`, or
    under an ancestor `NOT`) setting `CanBecomeOptional` on the OR fragment
    and `CanMakePredicateOptional` only on the matched parameter;
  - parameter/variable declarations (`ProcedureParameter`,
    `DeclareVariableElement`, `DeclareTableVariableStatement`) with type
    length/MAX/precision/scale, default value, OUTPUT, explicit nullability,
    usages, and predicate/fragment dependencies;
  - parameter usage collection in predicates and non-predicate clauses
    (SELECT, SET, GROUP BY, HAVING, ORDER BY, TOP, window, and FROM source
    expressions), stopping at nested query scopes.
- Extended `SqlTableAliasCollectorVisitor` to collect aliases/exposed names for
  the concrete table-source types and stopped alias collection at
  `ScalarSubquery` to prevent nested-scope alias leaks.
- Added own-ON unqualified-column detection: own ON remains excluded from
  usage flags but sets `HasUnqualifiedColumnReferences`, marks JOIN/scope
  ambiguous, and requires manual review for unused JOINs.
- Scope status now reflects predicate fragment status, unsupported/partial
  table sources, comma/multiple direct FROM items, derived-table joins, and
  MERGE (`RequiresManualReview`/`Low`).
- Improved aggregate detection to scan the root query scope (including HAVING)
  while excluding nested query scopes and windowed (`OVER`) function calls.
- Documented supported/unsupported constructs and limitations for INSERT ...
  SELECT, UPDATE/DELETE, MERGE, UNION, CTE/recursive CTE, CROSS/OUTER APPLY,
  derived tables, correlated subqueries, EXISTS/NOT EXISTS, window functions,
  GROUP BY/HAVING, DISTINCT/TOP, table variables, TVFs, OPENJSON, PIVOT/
  UNPIVOT, comma joins, parenthesized joins, OUTPUT, and dynamic SQL.
- Added diagnostics scenarios 20–37 to `Docs/Ai/DML_JOIN_DIAGNOSTICS.md` and
  expanded `Docs/Ai/JOIN_USAGE_ANALYSIS.md` and
  `Docs/Ai/JOIN_USAGE_ANALYSIS_GUIDE.md` (including developer how-to sections).
- Updated `Docs/Ai/DATABASE_DATA_DICTIONARY.md` to restate that the full
  analysis model is in-memory and requires no database changes.

### New Files

- `GenerateDynamicSql/Analysis/Join/SqlAnalysisModelCollector.cs`
- `GenerateDynamicSql/Analysis/Join/SqlPredicateAnalyzer.cs`
- `GenerateDynamicSql/Analysis/Join/SqlScopeStructureVisitor.cs`
- `GenerateDynamicSql/Models/Join/SqlAnalysisClause.cs`
- `GenerateDynamicSql/Models/Join/SqlAnalysisConfidence.cs`
- `GenerateDynamicSql/Models/Join/SqlAnalysisStatus.cs`
- `GenerateDynamicSql/Models/Join/SqlDataModificationInfo.cs`
- `GenerateDynamicSql/Models/Join/SqlLogicalOperator.cs`
- `GenerateDynamicSql/Models/Join/SqlParameterAnalysisInfo.cs`
- `GenerateDynamicSql/Models/Join/SqlParameterKind.cs`
- `GenerateDynamicSql/Models/Join/SqlParameterUsageInfo.cs`
- `GenerateDynamicSql/Models/Join/SqlPredicateInfo.cs`
- `GenerateDynamicSql/Models/Join/SqlPredicateType.cs`
- `GenerateDynamicSql/Models/Join/SqlQueryFragmentInfo.cs`
- `GenerateDynamicSql/Models/Join/SqlQueryScopeInfo.cs`
- `GenerateDynamicSql/Models/Join/SqlQueryScopeKind.cs`
- `GenerateDynamicSql/Models/Join/SqlScopeTableInfo.cs`
- `GenerateDynamicSql/Models/Join/SqlStatementKind.cs`
- `GenerateDynamicSql/Models/Join/SqlTableSourceKind.cs`
- `Docs/Ai/DML_JOIN_DIAGNOSTICS.md`

### Modified Files

- `GenerateDynamicSql/Analysis/Join/SqlJoinUsageAnalyzer.cs`
- `GenerateDynamicSql/Analysis/Join/SqlTableAliasCollectorVisitor.cs`
- `GenerateDynamicSql/Builders/SqlJoinReportBuilder.cs`
- `GenerateDynamicSql/Models/Join/SqlJoinInfo.cs`
- `GenerateDynamicSql/Models/Join/SqlJoinReportEntry.cs`
- `GenerateDynamicSql/Models/Results/Join/SqlJoinUsageAnalysisResult.cs`
- `Docs/Ai/JOIN_USAGE_ANALYSIS.md`
- `Docs/Ai/JOIN_USAGE_ANALYSIS_GUIDE.md`
- `Docs/Ai/CHANGELOG.md`
- `Docs/Ai/DATABASE_DATA_DICTIONARY.md`

### Preserved Behavior

- All 22 existing SELECT baseline scenarios passed through the temporary
  comparison harness (exit code 0, 0 failures).
- Existing SELECT diagnostic baseline files were not modified or regenerated.
- Analysis model has no dependency on `SqlJoinReportEntry`; report mapping is
  one-to-one from `SqlJoinInfo`.
- No automatic JOIN/predicate/fragment removal was introduced.

### Verification

- Built `GenerateDynamicSql/GenerateDynamicSql.csproj` with `dotnet build`
  (0 errors; only the two pre-existing `CS8602` warnings in
  `Generation/StoredProcedureDynamicSqlGenerator.cs`).
- Ran temporary diagnostic harnesses outside the repository:
  - 22-scenario SELECT baseline comparison: all passed;
  - new-feature/broader-construct probe: 21 scenarios parsed and produced
    expected scope/predicate/parameter/JOIN results.
- Temporary harnesses and generated script-dom artifacts were deleted after
  verification; tracked build artifacts are restored to their pre-build state.
- No test files or test-project files were created, modified, or run.
- No database changes or SQL executions were performed.

### Documented Limitations

- No full MERGE analysis; nested query joins are analyzed with
  `RequiresManualReview`.
- INSERT target/column metadata is not modeled.
- OUTPUT clauses, SET LHS JOIN usage, dynamic SQL, CTE lineage, and unqualified
  column resolution are not implemented.
- Comma joins are not emitted as JOIN entries; parenthesized join groups are
  only partially modeled; non-named/non-derived table sources are partial.

## 2026-12-18 — UPDATE/DELETE JOIN analysis and reusable DML model

### Findings

- The JOIN analyzer only handled `QuerySpecification`, so JOINs in
  `UPDATE ... FROM` and `DELETE ... FROM` clauses were not detected.
- UPDATE `SET` right-hand side dependencies were not modeled, and the containing
  statement kind and DML target were not exposed to consumers.
- Unqualified column references were silently ignored, leaving no ambiguity
  signal for scopes the analyzer cannot resolve.
- `UPDATE`/`DELETE` target and `FROM` aliases were not visible to nested
  subqueries or derived-table correlation analysis.

### Changes

- Added `SqlStatementKind` and `SqlDataModificationInfo`.
- Added `UpdateSpecification`/`DeleteSpecification` handling in
  `SqlJoinUsageAnalyzer`, including:
  - statement-kind tracking for `SELECT`, `INSERT`, `UPDATE`, `DELETE`, and
    `MERGE`;
  - DML `FROM`/JOIN analysis, `WHERE` analysis, and UPDATE `SET` right-hand
    side analysis;
  - target/alias resolution from `FROM` aliases;
  - DML and target alias scopes visible to nested subqueries and derived-table
    correlation;
  - `SqlDataModificationInfo` entries with target, SET columns, clause presence,
    and FROM-join count.
- Extended `SqlJoinInfo` and `SqlJoinReportEntry` with:
  `IsUsedInSet`, `HasUnqualifiedColumnReferences`, `StatementKind`,
  `IsDmlTarget`, `DmlTargetTableName`, and `DmlTargetAlias`.
- Updated `IsUsed` to include `IsUsedInSet` and `IsDmlTarget`.
- Updated `RequiresManualReview` to require manual review for every unused JOIN
  in an UPDATE or DELETE statement, in both analysis and report models.
- Updated `SqlJoinUsageAnalysisResult` with `DataModifications` and
  `HasDataModifications`.
- Updated `SqlJoinReportBuilder` to map all new JOIN fields one-to-one.
- Added `HasUnqualifiedColumnReferences` as an ambiguity flag for unqualified
  regular column references. It does not change `IsUsed`, but it contributes to
  `RequiresManualReview` in both analysis and report models.
- Hoisted DML target resolution and SET-column extraction into focused private
  helpers; preserved SELECT analysis behavior.

### Preserved Behavior

- Schema-qualified same-name table distinction.
- Explicit alias distinction and review behavior.
- Multi-level nested query alias shadowing.
- Own JOIN ON conditions do not mark the JOIN used; other JOIN conditions set
  `IsUsedInOtherJoin`.
- Derived table detection, correlation fields, and `CorrelationAnalysisPerformed`
  behavior.
- Usage flags, `IsUsed`, `IsPotentialRemovalCandidate`, and conservative
  `RequiresManualReview` semantics for the verified qualified-column SELECT
  scenarios.
- Pipeline and report APIs and one-to-one JOIN analysis/report field mapping.

### Limitations Documented

- No full MERGE analysis: nested query joins receive `StatementKind = Merge`, but
  MERGE target, ON, and WHEN actions are not modeled and no
  `SqlDataModificationInfo` entry is created.
- INSERT targets are not recorded as DML metadata.
- Comma joins, `OUTPUT` clauses, SET assignment left-hand sides as JOIN usage,
  unqualified column resolution, and some table-reference kinds remain
  unsupported.

### Diagnostics and Documentation

- Added `Docs/Ai/DML_JOIN_DIAGNOSTICS.md` with diagnostic scenarios and observed
  results; no test-project files were created, modified, or run.
- Updated `Docs/Ai/JOIN_USAGE_ANALYSIS.md`,
  `Docs/Ai/JOIN_USAGE_ANALYSIS_GUIDE.md`, and this changelog.

### Verification

- Built `GenerateDynamicSql/GenerateDynamicSql.csproj` with `dotnet build`
  (0 errors; two pre-existing `CS8602` warnings in
  `Generation/StoredProcedureDynamicSqlGenerator.cs`).
- Ran a temporary diagnostic harness outside the repository against the built
  library to verify SELECT preservation and UPDATE/DELETE scenarios.
- No test files were created, modified, or run.
- No database changes or SQL executions were performed.

## 2026-12-16 — JOIN Usage Analysis review and stabilization

### Findings

- `SqlJoinUsageAnalyzer.ColumnUsageVisitor` contained leftover unconditional
  `Console.WriteLine` diagnostics for every column reference and a hardcoded
  debug block for `Categories`.
- Qualifier matching checked the base table name even when a table had an
  explicit alias, which could attribute a reference to an unaliased table with
  the same base name to an aliased JOIN.
- The query's FROM aliases, query-shape flags (`QueryUsesDistinct`,
  `QueryUsesAggregates`, `QueryUsesTop`), and aggregate-name array were
  recomputed for every JOIN.
- Derived table correlation was invoked before checking for a missing derived
  table alias, and `SqlDerivedTableDependencyAnalyzer` could dereference a null
  `QueryExpression` on malformed AST input.
- `SqlTableAliasCollectorVisitor` returned early without calling
  `base.ExplicitVisit` when a named table had no identifiers or alias.
- Derived-table/correlated-derived-table flags were not explicitly included in
  `RequiresManualReview` for unknown/malformed join shapes.
- Some public model properties lacked XML documentation, and `SqlJoinInfo`
  contained a misplaced summary and commented-out `RequiresManualReview`
  implementation.

### Changes

- Removed all temporary `Console.WriteLine` debug output from JOIN analysis.
- Changed `IsMatchingTable` so an explicit alias matches only the alias; unaliased
  tables continue to match base/schema-qualified names by identifier suffix.
- Hoisted FROM alias collection, query-shape flag calculation, aggregate function
  names, and the derived table dependency analyzer out of the per-JOIN loop.
- Added null/missing-alias guards in derived table handling; preserved the
  public `SqlDerivedTableDependencyAnalyzer.Analyze` argument validation and its
  documented exception for missing derived table alias.
- Added `IsDerivedTable` and `IsCorrelatedDerivedTable` to
  `RequiresManualReview` in both `SqlJoinInfo` and `SqlJoinReportEntry`; formulas
  remain identical between analysis and report.
- Restored `base.ExplicitVisit` traversal in `SqlTableAliasCollectorVisitor`.
- Cleaned up and added XML documentation on public JOIN analysis types and
  properties.

### Preserved Behavior

- Schema-qualified same-name table distinction (Scenario A).
- Explicit alias distinction and review behavior (Scenario B).
- Multi-level nested query alias shadowing (Scenario C).
- Own JOIN ON conditions do not mark the JOIN used; other JOIN conditions set
  `IsUsedInOtherJoin` (Scenario D).
- Derived table detection, correlation fields, and `CorrelationAnalysisPerformed`
  behavior (Scenario E).
- Usage flags, `IsUsed`, `IsPotentialRemovalCandidate`, and conservative
  `RequiresManualReview` semantics (Scenario F).
- Pipeline and report APIs and one-to-one analysis/report field mapping.

### Documentation

- Added `Docs/Ai/JOIN_USAGE_ANALYSIS.md`
- Added `Docs/Ai/JOIN_USAGE_ANALYSIS_GUIDE.md`
- Added `Docs/Ai/DATABASE_DATA_DICTIONARY.md`
- Added `Docs/Ai/CHANGELOG.md`

Note: `Docs/Ai/PROJECT_CONTEXT.md` and other project-rule files were not present
in the repository; `Documents/` contained the existing handoff notes.

### Verification

- Built `GenerateDynamicSql/GenerateDynamicSql.csproj` with `dotnet build`.
- No tests were created, modified, or run.
- No database changes or SQL executions were performed.
