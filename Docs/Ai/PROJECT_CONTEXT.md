# Project Context — GenerateDynamicSql

Last updated: 2026-12-21

## What This Repository Is

`GenerateDynamicSql` is a .NET 8 class library (`GenerateDynamicSql/GenerateDynamicSql.csproj`)
built on `Microsoft.SqlServer.TransactSql.ScriptDom` `180.154.0`. It parses
T-SQL and analyzes JOIN usage, query/DML scopes, predicates/fragments, and
parameters from a `TSqlFragment`.

The repository is currently in the **Phase 1 Dynamic SQL Generator
implemented** stage:

- SQL analysis is implemented as a pure in-memory AST feature.
- The **Dynamic SQL Generator** Phase 1 (Mode A, preservation-only
  `sp_executesql` wrapping of a complete stored procedure) is implemented as
  `DynamicSqlGenerationPipeline` in `GenerateDynamicSql/Generation/DynamicSql/`
  with public contracts in `GenerateDynamicSql/Models/DynamicSql/` and
  `GenerateDynamicSql/Models/Results/DynamicSql/`. A 2026-12-20 hardening
  review fixed chunked-literal truncation safety (max-typed `CAST` expression;
  parameter definitions transported via a generated `NVARCHAR(MAX)` variable),
  malformed-model rejection robustness, order-independent predicate validation,
  type-metadata correspondence hardening, and independent output validation of
  slices/mappings/plans. Mode B (parameter-dependent query construction),
  Mode C (optimization), and the **C# Code Generator** are not implemented.
- The analysis model is the shared input contract for both generators; the
  Dynamic SQL Generator consumes `SqlJoinUsageAnalysisResult` read-only and
  never mutates it.
- The Dynamic SQL Generator architecture (including the 2026-12-20
  execution-scope feasibility review, Architecture Section 8A) is documented in
  `Docs/Ai/DYNAMIC_SQL_GENERATOR_ARCHITECTURE.md`; implemented API usage and
  behavior are in `Docs/Ai/DYNAMIC_SQL_GENERATOR_USAGE.md`. Existing legacy
  `Generation/` classes are unchanged whole-body wrappers that do not consume
  the analysis model.
- Section 8A requires a generator-side full-source AST scope/closure scan plus
  caller-supplied module `ANSI_NULLS`/`QUOTED_IDENTIFIER` metadata and explicit
  caller-permission/ownership-chaining verification; these are implemented in
  the Phase 1 pipeline. The hardening review likewise changed no analyzer,
  shared analysis-model, or legacy generator code, and no SQL is executed or
  database accessed. The shared Analysis Model remains read-only for the
  Dynamic SQL Generator and unchanged for the future C# Code Generator;
  C#-readiness gaps and priorities are documented in Architecture Section 12
  and the analysis contract.

The analyzer never executes SQL, never touches a database, and never removes or
rewrites JOINs, predicates, or SQL fragments.

## Product Architecture and Confirmed Direction (2026-12-21)

The long-term product vision is a **SQL Engineering and Code Generation
Platform**. Full product architecture, layer responsibilities, product rules,
roadmap, and future capabilities are in
`Docs/Ai/GENERATE_DYNAMIC_SQL_PRODUCT_ARCHITECTURE.md`; the existing
Dynamic SQL Generator technical documents remain authoritative for the current
Phase 1 implementation.

Confirmed platform/priority/execution decisions:

- **Platform:** Desktop and Web applications will share an independent Core
  Engine (SQL Parser, Shared SQL Analysis Engine/Model, generators, validation,
  diagnostics). The Core Engine must not depend on Desktop/Web UI,
  Blazor/ASP.NET, database connections, or a specific execution provider.
  Initial work stays in the existing project structure with logical boundaries
  first; no premature multi-project split or shared generation framework.
- **Development order:** (1) SQL Generator, (2) SQL Analysis Engine
  improvements required by generators, (3) SQL Execution Engine, (4) C# Code
  Generator, (5) Desktop/Web applications, (6) enterprise/commercial
  capabilities. The C# generator must reuse the shared Parser/Analyzer/Analysis
  Model rather than implementing separate SQL analysis.
- **SQL Generator scope:** stored procedures are the primary input and
  preservation of their external contract (name/schema, parameters/types/
  defaults/`OUTPUT`, return-value contract, logic, supported result-set
  behavior, procedure-level settings) is required, failing closed when a
  construct cannot be safely preserved. Standalone queries are a future input
  type and must remain standalone unless wrapping is explicitly requested.
  Current Phase 1 remains preservation-only stored-procedure Mode A.
- **Optional predicates (future rule):** only SQL `NULL` represents an empty
  optional parameter; `0`, `false`, `''`, whitespace, and other non-`NULL`
  values must not cause predicate removal. Only confidently identified optional
  predicates may be omitted under a configured NULL-only policy, with Boolean
  precedence/semantics preserved and runtime values parameterized. This is not
  implemented in Phase 1; existing `CanBecomeOptional`/`CanMakePredicateOptional`
  flags are review signals only.
- **Structural changes:** JOIN removal, SELECT-column removal, and other
  structural changes require explicit user approval plus dependency analysis,
  validation, and fail-closed review when dependencies cannot be established.
  Phase 1 performs no structural modifications.
- **Build Only vs Build & Execute:** generation, deployment, and execution are
  distinct operations. Generating SQL/C# must not automatically deploy or
  execute. Current Phase 1 is Build Only (no DB connection/SQL execution);
  SQL Execution Engine and explicit Build & Execute are planned for later
  phases. Optional predicate implementation, C# generation, Desktop/Web UI,
  and enterprise capabilities are likewise planned/deferred, not implemented.

## Repository Layout

| Path | Purpose |
| --- | --- |
| `GenerateDynamicSql/` | Library source (models, analysis, builders, pipelines, generation components). |
| `GenerateDynamicSql/Analysis/Join/` | JOIN usage analyzer, predicate analyzer, scope/table alias visitors, analysis model collector, derived-table dependency analyzer. |
| `GenerateDynamicSql/Models/Join/` | Reusable analysis model types (`SqlJoinInfo`, `SqlQueryScopeInfo`, `SqlDataModificationInfo`, predicates, fragments, parameters, enums). |
| `GenerateDynamicSql/Models/Results/Join/` | Top-level analysis/pipeline results (`SqlJoinUsageAnalysisResult`, `SqlJoinAnalysisPipelineResult`). |
| `GenerateDynamicSql/Builders/` | Report builders (`SqlJoinReportBuilder`); report entries mirror JOIN analysis one-to-one. |
| `GenerateDynamicSql/Pipelines/` | `SqlJoinAnalysisPipeline` (analysis + report). |
| `GenerateDynamicSql/Generation/` | Existing legacy generation helpers (for example `StoredProcedureDynamicSqlGenerator`); not part of the JOIN analysis model. |
| `GenerateDynamicSql/Generation/DynamicSql/` | Phase 1 Dynamic SQL Generator: public `DynamicSqlGenerationPipeline` and internal validation/scan/eligibility/planning/assembly/output-validation components. |
| `GenerateDynamicSql/Models/DynamicSql/` and `GenerateDynamicSql/Models/Results/DynamicSql/` | Public Dynamic SQL Generator contracts (request/procedure metadata/options/diagnostics/parameter/mapping models and result/status). |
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

- Do not implement Mode B/Mode C Dynamic SQL generation, extend the generator
  beyond Phase 1, or implement the C# Code Generator unless explicitly asked.
  Preserve Mode A fail-closed eligibility and the existing legacy APIs.
- Preserve three-valued SQL logic, operator precedence, negation, and outer
  join semantics. Never treat optionality/unused flags as automatic removal
  permission. All runtime values in future generated SQL must be parameterized.
  Future NULL-only optional predicate behavior (only SQL NULL is empty; 0,
  false, '', and whitespace are valid non-NULL values) must follow the product
  architecture and requires reconciliation with the deferred Mode B design
  before implementation; JOIN/SELECT-column/structural removal requires
  explicit user approval plus mandatory dependency analysis and validation.
- Treat execution-scope semantics as mandatory eligibility gates for
  generation (Architecture Section 8A): whole-body `sp_executesql` wrapping is
  not universally semantics-preserving; known scope-induced semantic changes
  require `RequiresManualReview` (never warnings), warnings are only for
  whole-body-preserved constructs/partial analysis, and syntactic reparse is
  not semantic proof.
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
| `Docs/Ai/GENERATE_DYNAMIC_SQL_PRODUCT_ARCHITECTURE.md` | Product vision, platform strategy (Desktop/Web shared Core Engine), development priority, layered architecture/dependency rules, SQL Generator requirements (stored procedures and future standalone queries), NULL-only optional predicate rules, JOIN/structural approval policy, Build Only vs Build & Execute, future C# Code Generator requirements, shared Analysis Model boundaries/gaps, enterprise strategy, product roadmap, and future capabilities. |
| `Docs/Ai/JOIN_USAGE_ANALYSIS.md` | Detailed technical architecture, model semantics, supported constructs, limitations, performance notes. |
| `Docs/Ai/JOIN_USAGE_ANALYSIS_GUIDE.md` | Operator/developer guide: invocation, field-by-field interpretation, examples, extension guide, troubleshooting. |
| `Docs/Ai/ANALYSIS_MODEL_CODE_GENERATION_CONTRACT.md` | Ten-section readiness contract for future Dynamic SQL and C# generators. |
| `Docs/Ai/DYNAMIC_SQL_GENERATOR_ARCHITECTURE.md` | Dynamic SQL Generator architecture and design (Phase 1/Mode A implemented 2026-12-20; Mode B/C proposed/deferred): existing assessment, input/output contracts, modes, reconstruction/parameter safety, eligibility, validation, folder layout, phases, decisions, and Section 8A execution-scope semantics/conservative preservation eligibility (scope inventory, AST detection, model gaps, parameter-transfer assumptions, hard gates). |
| `Docs/Ai/DYNAMIC_SQL_GENERATOR_USAGE.md` | Implemented Phase 1 developer usage guide: public API, request requirements, eligibility/hard gates, parameter transfer, body preservation/wrapper, diagnostics, unsupported patterns, validation guarantees/limitations. |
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
- Execution-scope/metadata gaps (Architecture Section 8A): the main Analysis
  Model does not expose `RETURN`, control flow, `TRY...CATCH`/error functions,
  transactions, cursors, temporary tables (separate helper not in the
  generation contract), module/identity/global variables, SET options, or
  permissions; parameter usages cover only analyzed query/DML clauses (missing
  `SET`, `INSERT ... VALUES`, `IF`/`WHILE`, `EXEC` args, `PRINT`,
  `RAISERROR`/`THROW`, `WAITFOR`, `RETURN`, `FETCH ... INTO`, cursor ops, and
  nested dynamic SQL bindings); parameter metadata lacks declaration offsets,
  TVP `READONLY`/table-type classification, and cursor `VARYING`/type flags;
  creation-time `ANSI_NULLS`/`QUOTED_IDENTIFIER` and caller permission/ownership
  metadata are not modeled. Phase 1 Mode A therefore uses a generator-side
  full-source AST scope/closure verification scan plus caller-supplied
  metadata/preconditions, not just the model. Reparse is syntactic/structural
  validation only; SQL Server execution compatibility is not claimed or
  executed-verified.
- Product capabilities beyond the current library and Phase 1 generator —
  standalone-query generation, optional predicate generation implementation,
  SQL Execution Engine/deployment and Build & Execute, C# Code Generator,
  Desktop/Web UI, generation profiles/batch processing, and enterprise
  capabilities — are planned/deferred and are documented in
  `Docs/Ai/GENERATE_DYNAMIC_SQL_PRODUCT_ARCHITECTURE.md`.
