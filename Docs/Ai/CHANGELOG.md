# Changelog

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
