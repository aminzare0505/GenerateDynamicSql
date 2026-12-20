# Project Context — GenerateDynamicSql

Last updated: 2026-12-19

## What This Repository Is

`GenerateDynamicSql` is a .NET 8 class library (`GenerateDynamicSql/GenerateDynamicSql.csproj`)
built on `Microsoft.SqlServer.TransactSql.ScriptDom` `180.154.0`. It parses
T-SQL and analyzes JOIN usage, query/DML scopes, predicates/fragments, and
parameters from a `TSqlFragment`.

The repository is currently in the **analysis-model and readiness stage**:

- SQL analysis is implemented as a pure in-memory AST feature.
- The future **Dynamic SQL Generator** (`sp_executesql` body generation) and
  **C# Code Generator** are not implemented yet.
- The analysis model is the shared input contract for both future consumers.
- The proposed future Dynamic SQL Generator architecture (not implemented) is
  documented in `Docs/Ai/DYNAMIC_SQL_GENERATOR_ARCHITECTURE.md`; existing
  `Generation/` classes are legacy whole-body wrappers that do not consume the
  analysis model.

The analyzer never executes SQL, never touches a database, and never removes or
rewrites JOINs, predicates, or SQL fragments.

## Repository Layout

| Path | Purpose |
| --- | --- |
| `GenerateDynamicSql/` | Library source (models, analysis, builders, pipelines, generation components). |
| `GenerateDynamicSql/Analysis/Join/` | JOIN usage analyzer, predicate analyzer, scope/table alias visitors, analysis model collector, derived-table dependency analyzer. |
| `GenerateDynamicSql/Models/Join/` | Reusable analysis model types (`SqlJoinInfo`, `SqlQueryScopeInfo`, `SqlDataModificationInfo`, predicates, fragments, parameters, enums). |
| `GenerateDynamicSql/Models/Results/Join/` | Top-level analysis/pipeline results (`SqlJoinUsageAnalysisResult`, `SqlJoinAnalysisPipelineResult`). |
| `GenerateDynamicSql/Builders/` | Report builders (`SqlJoinReportBuilder`); report entries mirror JOIN analysis one-to-one. |
| `GenerateDynamicSql/Pipelines/` | `SqlJoinAnalysisPipeline` (analysis + report). |
| `GenerateDynamicSql/Generation/` | Existing generation helpers (for example `StoredProcedureDynamicSqlGenerator`); not part of the JOIN analysis model. |
| `GenerateDynamicSql/Analysis/TemporaryTables/` and related | Temporary-table analysis and other existing helpers. |
| `GenerateDynamicSqlTest/` | Existing local test/diagnostic runner project; **do not create, modify, delete, or run test files/runners** during review tasks. |
| `Docs/Ai/` | Current architecture, operator guide, diagnostics, data dictionary, changelog, and generation contract. |
| `Documents/` | Historical handoff notes and samples (some are dated/legacy). |

## Current Architecture (High Level)

1. Parse SQL with `TSql160Parser` into a `TSqlFragment`.
2. Run `SqlJoinAnalysisPipeline.Analyze(fragment)` or
   `new SqlJoinUsageAnalyzer().Analyze(fragment)`.
3. `SqlJoinUsageAnalyzer` traverses statements/scopes with a private
   `JoinQueryVisitor`:
   - tracks `StatementKind` (`Select`, `Insert`, `Update`, `Delete`, `Merge`)
     so nested query specs inherit their containing statement;
   - registers query/DML scopes (parent/child, tables, aliases, root offsets,
     shape flags, outer references);
   - collects JOINs and usage per clause (`Select`, `Where`, `OtherJoin`,
     `GroupBy`, `Having`, `OrderBy`, `Set`);
   - analyzes UPDATE `SET` assignment right-hand sides and function-call SET
     arguments, plus table-variable DML targets;
   - delegates predicate trees/fragments to `SqlPredicateAnalyzer` and
     parameter declarations/usages to `ParameterUsageCollectorVisitor`.
4. `SqlAnalysisModelCollector` builds final scopes with resolved
   status/confidence, predicates/fragments, and merged parameter metadata.
5. `SqlJoinReportBuilder` projects each `SqlJoinInfo` to a
   `SqlJoinReportEntry` one-to-one; report models are not inputs to the
   analysis model.

Key analysis-model details live in `Docs/Ai/JOIN_USAGE_ANALYSIS.md`; the
generator-facing contract is `Docs/Ai/ANALYSIS_MODEL_CODE_GENERATION_CONTRACT.md`.

## Model Summary

- **Status/confidence:** `FullyAnalyzed`/`High`, `PartiallyAnalyzed`/`Medium`,
  `Ambiguous`/`Low`, `RequiresManualReview`/`Low`, `Unsupported`/`Low`,
  `Unknown`. Conservative precedence: unsupported → ambiguity → manual
  review/MERGE → partial → fully analyzed.
- **Scopes:** tree of `Select`/`Update`/`Delete` scopes (INSERT/MERGE nested
  SELECTs are `Select` with inherited statement kind); root offsets; local
  tables with written identifiers; exposed aliases; direct-only
  `OuterReferencedAliases` (no transitive propagation, local aliases shadow
  enclosing aliases).
- **JOINs:** table/alias/source kind/written identifiers, scope/statement,
  DML target context, usage flags, ambiguity, derived-table correlation,
  status/confidence, and `RequiresManualReview`. Unused JOINs are only
  potential review candidates.
- **Predicates/fragments:** WHERE/HAVING/JOIN ON trees (AND/OR/NOT maps to
  `LogicalGroup`; parentheses unwrapped), one generated-text fragment per
  predicate, direct references only (stops at nested scopes), conservative
  optional-predicate signal (`@p IS NULL OR ...` with same direct parameter,
  suppressed under `NOT`), and `Other` leaf type marked
  `RequiresManualReview`/`Low` unless unqualified ambiguity takes precedence.
- **DML:** UPDATE/DELETE metadata per statement:
  - named targets (including alias resolution from `FROM`),
  - table-variable targets (`@t`, `TargetSourceKind = TableVariable`, scope
    partial),
  - SET columns for assignment clauses and function-call SET clauses (for
    example `column.modify(...)` call-target identifiers),
  - `HasFunctionCallSetClauses` / `HasUnresolvedSetClauseColumns`;
    function-call SET clauses conservatively mark scope partial,
  - function-call SET arguments count toward JOIN and parameter usage;
  - table-variable targets count toward parameter usage and exposed names.
- **Parameters:** declarations (`ProcedureParameter`, `LocalVariable`,
  `TableVariable`, `ReferenceOnly`) with type/default/output/nullability
  metadata; usages across predicate and non-predicate clauses (including
  function-call SET args and table-variable DML targets); predicate/fragment
  dependencies and optionality signal.

## Build and Verification

- SDK: .NET 8 (`net8.0`, nullable enabled, implicit usings enabled).
- Build command:
  `dotnet build GenerateDynamicSql/GenerateDynamicSql.csproj`
- Expected baseline: **0 errors** and two pre-existing `CS8602` warnings in
  `GenerateDynamicSql/Generation/StoredProcedureDynamicSqlGenerator.cs`
  (lines 162 and 216). Any other warning is new and must be reviewed.
- To avoid perturbing tracked build artifacts, optionally build with `-o` to
  a temporary directory outside the repository (for example under the session
  temp folder). Tracked files
  `GenerateDynamicSql/bin/Debug/net8.0/GenerateDynamicSql.dll` and `.pdb`
  exist in git; avoid committing build outputs unless intentionally updating
  them. Use `git status` to confirm only intended source/doc changes remain.
- Verification for analysis changes: use a temporary external harness outside
  the repository referencing the built `GenerateDynamicSql.dll` and ScriptDom
  package; delete temporary harness outputs when finished. Never create,
  modify, delete, or run repository test files/diagnostic runners, and never
  execute SQL against a database.

## Working Rules and Guardrails

- Do not implement the Dynamic SQL or C# generators unless explicitly asked.
- Preserve three-valued SQL logic, operator precedence, negation, and outer
  join semantics. Never treat optionality/unused flags as automatic removal
  permission. All runtime values in future generated SQL must be parameterized.
- Keep analysis model and report model decoupled: `SqlJoinReportEntry` mirrors
  `SqlJoinInfo`, while scopes/predicates/fragments/parameters/DML live in the
  analysis result only.
- Do not touch `RagAssistant.Evaluation` (not part of this repository) or any
  test/diagnostic runner files.
- Update the relevant docs when model behavior/API changes:
  `JOIN_USAGE_ANALYSIS.md`, `JOIN_USAGE_ANALYSIS_GUIDE.md`,
  `ANALYSIS_MODEL_CODE_GENERATION_CONTRACT.md`, `PROJECT_CONTEXT.md`,
  `CHANGELOG.md`, and `DATABASE_DATA_DICTIONARY.md` when database impact is
  relevant.

## Docs Index

| Document | Contents |
| --- | --- |
| `Docs/Ai/PROJECT_CONTEXT.md` | This orientation and working-context document. |
| `Docs/Ai/JOIN_USAGE_ANALYSIS.md` | Detailed technical architecture, model semantics, supported constructs, limitations, performance notes. |
| `Docs/Ai/JOIN_USAGE_ANALYSIS_GUIDE.md` | Operator/developer guide: invocation, field-by-field interpretation, examples, extension guide, troubleshooting. |
| `Docs/Ai/ANALYSIS_MODEL_CODE_GENERATION_CONTRACT.md` | Ten-section readiness contract for future Dynamic SQL and C# generators. |
| `Docs/Ai/DYNAMIC_SQL_GENERATOR_ARCHITECTURE.md` | Proposed (not implemented) Dynamic SQL Generator architecture: existing assessment, input/output contracts, modes, reconstruction/parameter safety, eligibility, validation, folder layout, phases, and decisions. |
| `Docs/Ai/DML_JOIN_DIAGNOSTICS.md` | Recorded diagnostic scenarios and observations (reference, not tests). |
| `Docs/Ai/DATABASE_DATA_DICTIONARY.md` | Confirms the analysis feature has no database schema/data impact. |
| `Docs/Ai/CHANGELOG.md` | Chronological changes, findings, preserved behavior, verification, and limitations. |

## Current Known Gaps (Summary)

- No full MERGE analysis; no INSERT target/column metadata; no `OUTPUT` clause
  modeling.
- Function-call SET mutator semantics are preserved conservatively, not fully
  modeled; table-variable schema/body columns are not modeled; DML target
  kinds beyond named tables and table variables are not resolved.
- Comma joins and parenthesized join groups are partial; non-named/non-derived
  table sources are recognized conservatively and marked partial; unqualified
  columns are not resolved; CTE/UNION lineage, dynamic SQL strings, and
  case-sensitive collations are not modeled.
- Scope offsets point at root specifications, not full statement/CTE/UNION
  wrappers.
