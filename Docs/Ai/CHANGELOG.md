# Changelog

## 2026-12-21 — Product architecture documentation confirmed

### Documentation added

- Added `Docs/Ai/GENERATE_DYNAMIC_SQL_PRODUCT_ARCHITECTURE.md` documenting the
  confirmed long-term product vision (SQL Engineering and Code Generation
  Platform), capability status (implemented/partially implemented/planned/
  deferred), Desktop/Web shared Core Engine platform strategy and Core Engine
  independence constraints, logical layered architecture and dependency
  direction (Presentation, Application Layer, Core Engine, Infrastructure),
  development priority order, and the current-versus-planned boundary.
- Documented SQL Generator requirements: stored procedures as the primary
  priority with external-contract preservation and fail-closed behavior;
  future standalone-query input/output that must not be wrapped in a stored
  procedure unless explicitly requested; NULL-only optional predicate rules
  (`0`, `false`, `''`, whitespace, and other non-NULL values must not cause
  removal; no runtime value concatenation); JOIN/SELECT-column/structural
  modification approval, mandatory dependency analysis, validation, and
  preview/diff workflow; and the distinction between artifact generation,
  deployment, and execution.
- Documented Build Only and Build & Execute operating modes and that the
  current Phase 1 repository is Build Only with no database connection or SQL
  execution; the future SQL Execution Engine/execution provider and explicit
  workflow are planned.
- Documented future C# Code Generator requirements: reuse of the shared SQL
  Parser/Analyzer/Analysis Model, SQL Server/file/directory input sources,
  generated method/request/output models, SQL-to-C# type mapping, nullability/
  defaults, OUTPUT/RETURN support, optional async, NULL-only dynamic query
  construction, dependency-aware optional column selection, ADO.NET/Dapper
  provider options, no Blazor/ASP.NET/UI coupling, and separate Build Only vs
  Build & Execute options.
- Documented shared Analysis Model current capabilities, known gaps classified
  for future C# readiness, and separation among shared SQL analysis,
  Dynamic SQL generator-specific, C# generator-specific, execution-provider-
  specific, and UI/application-specific information.
- Documented enterprise/deployment direction (self-hosted/on-premises,
  hosted/cloud, configurable profiles, batch stored-procedure processing,
  auditability/approval workflows), the phased product roadmap (Phase 0
  documentation through Phase 7 enterprise), and possible future capabilities
  (SQL Diff/change review, Dependency Graph, batch generation, Execution Plan
  Analysis, Performance Benchmarking, Schema Change Detection, Regression
  Comparison, CI/CD Integration) without expanding immediate scope.

### Documentation updated

- Updated `Docs/Ai/PROJECT_CONTEXT.md` with a concise reference to the product
  architecture, confirmed platform/priority/execution decisions, NULL-only
  optional-predicate/structural-modification rules, docs-index entry, working
  guardrail, and product-gap reference while preserving current implementation
  context.
- Added a cross-reference note to
  `Docs/Ai/DYNAMIC_SQL_GENERATOR_ARCHITECTURE.md` clarifying that product-level
  vision/strategy/roadmap are in the new product architecture document and
  that this document remains the technical design for the stored-procedure
  Dynamic SQL Generator; future product Phase 2 optional-predicate work must
  be reconciled with the deferred Mode B design before implementation.
- No direct conflicts with existing technical decisions required changing
  implementation requirements. Existing Phase 1 Mode A behavior, shared
  analysis contract, legacy APIs, and documented history are preserved.

### Scope confirmation

- Documentation-only update: no application source code, public API, Analysis
  Model, SQL Generator implementation, SQL Server connection/execution, or
  test project/diagnostic runner files were created, modified, deleted, or
  executed. No database or SQL execution was performed.

## 2026-12-20 — Phase 1 Dynamic SQL Generator hardening and shared-model compatibility review

### Verified defects fixed

- **Chunked-literal truncation safety (critical):** `DynamicSqlAssembler`
  emitted bounded non-MAX national literals joined by `+`
  (`N'chunk1' + N'chunk2' ...`). SQL Server derives concatenation expression
  types from operands, so the chain could be capped/truncated before
  assignment to an `NVARCHAR(MAX)` variable. The first literal is now wrapped
  as `CAST(N'...' AS NVARCHAR(MAX))`, making the left-associative expression
  max-typed throughout; escaping, 4000-code-unit chunks, surrogate-pair
  boundary backoff, CRLF/LF/comments/Unicode preservation, and exact decoded
  body equality remain unchanged. Both body and parameter-definition literals
  use this encoding.
- **Parameter-definitions transport T-SQL validity:** passing a `CAST`
  expression directly as the second `sp_executesql` argument is invalid
  `EXECUTE` syntax. `DynamicSqlParameterPlanner`/`DynamicSqlAssembler` now
  allocate a second collision-free generated `NVARCHAR(MAX)` variable for
  parameter definitions, assign it with the max-typed literal expression, and
  pass that variable to `sys.sp_executesql`. Wrapper shape is three statements
  without transferred parameters and five with them.
- **Malformed Analysis Model rejection:** duplicate or null parameter names in
  `Analysis.Parameters` could throw during declaration correspondence and
  return `Failed` (`DSG-FAIL-004`) instead of `Rejected`. `DynamicSqlAnalysisValidator`
  now short-circuits between validation stages and builds declaration lookups
  defensively, returning `Rejected` (`DSG-GATE-009`/model diagnostics).
- **Predicate parent validation:** child-before-parent predicate collections
  skipped scope/span parent checks. Predicate parent validation is now a
  complete second pass independent of collection order.
- **Type-metadata correspondence hardening:** `TryParseProcedureTypeSnippet`
  now verifies the exact expected procedure-body shape so model type text with
  trailing SQL cannot masquerade as a matching type.
- **Output validation independence:** `DynamicSqlOutputValidator` now also
  verifies max-typed literal decoding (`CAST` + national literals only),
  definitions-variable declaration/assignment/text equality, request body span
  vs complete body slice, structure-plan offsets/slices, source-mapping bounds
  and slice correspondence, collision-free generated variable names, and
  parameter plan name/order/type/metadata against AST-scanned procedure
  parameters.
- **Determinism:** temporary-table external-reference and missing-parameter
  diagnostics are emitted in stable sorted order.

### Preserved behavior / shared architecture

- Preservation-only Mode A behavior, Section 8A hard gates, public contracts,
  and legacy APIs are unchanged; no JOIN/predicate rewriting, optimization,
  partial-body generation, Mode B/C, `RETURN` lowering, or C# generation was
  added. No files under `Analysis/Join/`, `Models/Join/`,
  `Models/Results/Join/`, `Pipelines/`, or legacy `Generation/`/`Parsing/`
  were modified. The Analysis Model remains read-only for the Dynamic SQL
  Generator and unchanged for the future C# Code Generator; C# readiness gaps
  and priorities are documented in `DYNAMIC_SQL_GENERATOR_ARCHITECTURE.md`
  Section 12.
- Updated `DYNAMIC_SQL_GENERATOR_ARCHITECTURE.md` (hardened literal/grammar
  design, validation checks, Section 17 hardening summary), 
  `DYNAMIC_SQL_GENERATOR_USAGE.md` (layout, truncation guarantees, wrapper
  shape, validation guarantees), and `PROJECT_CONTEXT.md`.

### Verification

- Build: 0 errors; only the two pre-existing `CS8602` warnings in legacy
  `StoredProcedureDynamicSqlGenerator.cs` (lines 162 and 216); no new warnings.
- Temporary external in-memory ScriptDom harness (outside the repository,
  removed after verification; no SQL execution/database access) verified:
  short/long chunked and unchunked bodies decoded byte-for-byte (including
  quotes, CRLF/LF, comments, Unicode/surrogate pairs, and a surrogate pair
  straddling the 4000-unit chunk boundary); `CAST` first operand; parameter
  definitions >4000 units; OUTPUT/unused/max/decimal/sysname/xml/nullable
  parameters; duplicate-malformed-model rejection; malformed type injection
  rejection; local table variables/cursors not bound; unresolved variables;
  nested `EXEC` named targets; collision-free generated names; TVP/UDT/cursor
  parameter gates; reversed predicate ordering; and mappings/SourceMappings.
- No repository test project/file or diagnostic runner was created, modified,
  deleted, or executed. No SQL was executed against a database. Reparse and
  structural validation are not claimed as SQL Server runtime compatibility.

## 2026-12-20 — Phase 1 Dynamic SQL Generator implementation (Mode A, preservation-only)

### Changes

- Implemented the Phase 1 preservation-only Dynamic SQL Generator in
  `GenerateDynamicSql/Generation/DynamicSql/` (namespace
  `GenerateDynamicSql.Generation.DynamicSql`):
  - public `DynamicSqlGenerationPipeline.Generate(DynamicSqlGenerationRequest)`
    orchestrates staged request validation, source parsing/correspondence,
    read-only Analysis Model validation, full-source AST scope/closure scan,
    eligibility evaluation, structure/fragment planning, parameter planning,
    deterministic wrapper assembly, and output/inner-SQL validation.
  - internal components: `DynamicSqlInputValidator`,
    `DynamicSqlAnalysisValidator`, `DynamicSqlSourceCorrespondence` (source
    analyzer, parse/hash/type-snippet helpers), `DynamicSqlScopeSensitivityScanner`,
    `DynamicSqlEligibilityEvaluator`, `DynamicSqlStructurePlanner` (with
    `DynamicSqlFragmentSelector`), `DynamicSqlParameterPlanner`,
    `DynamicSqlAssembler`, `DynamicSqlOutputValidator`, and
    `DynamicSqlDiagnosticsBuilder`.
- Added public contracts with XML documentation in
  `GenerateDynamicSql/Models/DynamicSql/` and
  `GenerateDynamicSql/Models/Results/DynamicSql/`: request, stored-procedure
  metadata (`ProcedureName`, nullable `SchemaName`, `BodyStartOffset`,
  `BodyLength`, optional `ExpectedSourceHash`, nullable `AnsiNullsOn`/
  `QuotedIdentifierOn`), options (Mode `PreserveSemantics`,
  `ChunkLargeSqlLiterals`, `IncludeSourceMappings`, `GeneratedVariablePrefix`
  default `@__GDS_`, `CallerPermissionsVerified`,
  `SelectedOptionalPredicateIds`), eligibility/status enums, diagnostics,
  stable diagnostic codes (`DSG-INPUT-*`, `DSG-MODEL-*`, `DSG-OPTION-*`,
  `DSG-GATE-*`, `DSG-WARN-*`, `DSG-INFO-*`, `DSG-FAIL-*`), generated parameter
  info, source mappings, and result.
- Implemented fail-closed Section 8A gates: complete body span and no outside
  statements; `RETURN`; module identity (`@@PROCID`, `@@NESTLEVEL`,
  `ERROR_PROCEDURE()`, `ERROR_LINE()`); entry-reaching `@@ROWCOUNT`/`@@ERROR`;
  in-body `SET ANSI_NULLS`/`QUOTED_IDENTIFIER` and batch-control SET options;
  in-body `EXECUTE AS`/`REVERT`; TVP/cursor/unsupported user-defined-type
  parameters; unresolved/reference-only variables and duplicate declarations;
  non-temp DDL/admin; `MERGE`; unresolved DML metadata;
  `Unsupported`/`Unknown`/unrecognized constructs; missing/mismatched/off
  module SET metadata; unverified caller permissions when schema objects/
  procedures are referenced; generated-name collision exhaustion; parameter
  closure failures. Whole-body preserved constructs/partial analysis produce
  warnings only. `RequiresManualReview`/`Rejected`/`Failed` never return SQL;
  invalid input/hash/correspondence is rejected; assembly/output-validation
  failures return `Failed`.
- Implemented parameter transfer from full-AST closure: only referenced scalar
  procedure parameters are declared/bound, in declaration order, preserving
  names/types/length/MAX/precision/scale/`OUTPUT`; locals/table variables/
  cursors remain in the preserved batch and are never scalar-bound; nested
  `EXEC` named-argument targets are not treated as outer references but are
  collision-scanned; generated SQL variable names are collision-checked
  against all discovered source names.
- Implemented deterministic wrapper assembly preserving header/body/suffix
  byte-for-byte: original header + fixed CRLF generated wrapper (single
  `NVARCHAR(MAX)` declaration, assignment of escaped/chunked national string
  literals joined by `+`, direct `sys.sp_executesql` call with optional
  definitions/bindings) + original suffix; national literal escaping doubles
  quotes, chunks at 4000 UTF-16 code units with surrogate-pair boundary
  backoff; runtime values are never concatenated. Source mappings are emitted
  when requested. Output validation reparses the generated script and inner
  SQL with `TSql160Parser(initialQuotedIdentifiers: true)`, checks wrapper
  shape, single `sys.sp_executesql`, 1:1 declaration/binding/type/`OUTPUT`/
  order, decoded body equality with original body, header/suffix equality,
  name uniqueness/collisions, and re-scans inner SQL for scope/closure gates.
- Added `Docs/Ai/DYNAMIC_SQL_GENERATOR_USAGE.md` (concise implemented Phase 1
  developer usage guide covering API usage, request requirements,
  eligibility/hard gates, parameter transfer, body preservation, diagnostics,
  unsupported patterns, validation guarantees/limitations); updated
  `Docs/Ai/DYNAMIC_SQL_GENERATOR_ARCHITECTURE.md` status/implementation
  section references/phases/folder list, and updated
  `Docs/Ai/PROJECT_CONTEXT.md` status/layout/rules/docs index/known gaps.

### Preserved Behavior / Verification

- Existing public APIs and legacy generator/parsing/analyzer/analysis-model
  code and report behavior were not modified; `SqlJoinUsageAnalysisResult` and
  the caller's Analysis Model snapshot are never mutated. No database/SQL
  execution was performed (`TSql160Parser` parse/reparse in memory only).
- No repository test project/file or diagnostic runner was created, modified,
  deleted, or run. Verification used a temporary external harness outside the
  repository (removed after use) covering representative success, warning,
  manual-review, rejection, output-validation/inner-scan paths, parameter
  type/default/`OUTPUT`/unused/collision cases, nested `EXEC` named arguments,
  literal chunking/escaping (including quotes/surrogates), header/suffix
  preservation, `GO` suffix, `CREATE OR ALTER`/`ALTER`, and key
  scope/DDL/DML gates. Build: 0 errors; only the two pre-existing `CS8602`
  warnings in legacy `StoredProcedureDynamicSqlGenerator.cs` (lines 162, 216)
  plus no XML-doc warnings for the new public contracts.
- Unverified: actual SQL Server execution/deployment compatibility, semantic
  equivalence under runtime/permission/ownership-chaining/settings/collation
  conditions, Mode B/C, `RETURN` lowering, partial-body transformation, and
  C# Code Generator. Reparse/structural validation is not semantic proof; no
  SQL Server compatibility is claimed. Case-sensitive collation identifier
  behavior and opaque nested dynamic/`EXEC` text remain documented limitations.

## 2026-12-20 — Execution-scope feasibility review and conservative preserve-semantics eligibility (documentation only)

### Changes

- Added **Section 8A** to `Docs/Ai/DYNAMIC_SQL_GENERATOR_ARCHITECTURE.md`:
  execution-scope semantics of `sys.sp_executesql` vs. a stored procedure
  module; feasibility conclusion (whole-body preservation conditionally
  viable, not universally semantics-preserving); scope-sensitive construct
  inventory with verified ScriptDom node types, detection reliability
  (`Reliable`/`Partial`/`Unsupported`), current Analysis Model detection and
  model gaps; required generator-side full-source AST scope/closure scan
  capabilities; conservative eligibility rules, hard gates, decision table
  with examples, initial boundaries/unsupported constructs, residual
  limitations, validation of eight parameter/variable transfer assumptions,
  and sources consulted.
- Added cross-references/cross-cutting updates in the architecture document:
  Scope gates as hard eligibility input (Sections 1, 5, 8), proposed request
  additions `AnsiNullsOn`/`QuotedIdentifierOn` and
  `CallerPermissionsVerified` (Section 4), parameter closure note (Section 7),
  full-AST validation/header invariants (Sections 9–10), scope-related
  unsupported/limitation rows (Section 11), scanner file in proposed folder
  structure (Section 14), implementation phases 3–5 updated (Section 15), and
  decisions #12–#17, rejected alternatives, and approval-required items 7–10
  (Section 16).
- Updated `Docs/Ai/PROJECT_CONTEXT.md` (last updated, execution-scope review
  summary, working rule, docs index, known-gaps summary) and this changelog.
  `ANALYSIS_MODEL_CODE_GENERATION_CONTRACT.md` and other docs were not
  modified because the contract's existing rules/gaps remain accurate and the
  new gates are generator-side design.

### Findings

- `sp_executesql` executes as a separate compiled batch/scope: outer variables
  and cursors are inaccessible; local variables/cursors inside are invisible
  outside; database-context changes end at the `sp_executesql` statement;
  `@@NESTLEVEL` increases; the dynamic batch is not the named module.
- Whole-body moves preserve relative statement execution, statement-adjacent
  `@@ROWCOUNT`/`@@ERROR`, `SCOPE_IDENTITY()` scope, session identity/table
  scope, temp-table lifetime relative to module exit, and same-batch
  `TRY...CATCH` error message/number/severity/state, but change or risk:
  module identity (`@@PROCID`), `@@NESTLEVEL`, `ERROR_PROCEDURE()`/
  `ERROR_LINE()`, entry-reaching `@@ROWCOUNT`/`@@ERROR`, `RETURN` behavior
  (return-with-value illegal in dynamic SQL; return code not propagated),
  creation-time `ANSI_NULLS`/`QUOTED_IDENTIFIER` settings (and in-body
  `SET QUOTED_IDENTIFIER`/`SET ANSI_NULLS` behavior), ownership chaining/
  caller permissions (dynamic SQL has no owner), table-valued/cursor/
  user-defined-type parameter binding (model lacks `READONLY`/table-type/
  `VARYING` metadata), `EXECUTE AS`/`REVERT` body statements, and compile-time/
  caller-visible exit state.
- The Analysis Model alone cannot establish eligibility or parameter closure:
  usages are collected only in analyzed query/DML clauses (and queries without
  `FROM` are skipped) while the model lacks control-flow, scope/error/module,
  cursor, transaction, SET, temp-table-in-contract, and permission metadata.
  Initial Mode A therefore needs the generator-side full-source AST scan (a
  fail-closed eligibility/closure check, not semantic re-analysis) plus
  caller-supplied module SET metadata and explicit permission verification.
- Verified ScriptDom `180.154.0` node types used in the inventory include
  `GlobalVariableExpression`, `FunctionCall`, `ParameterlessCall`,
  `ProcedureParameter` (`Modifier`, `IsVarying`), `ReturnStatement`,
  `GoToStatement`, `LabelStatement`, `TryCatchStatement`, `ThrowStatement`
  (not `RaiserrorStatement`), `RaiseErrorStatement`,
  `WaitForStatement`, transaction/cursor nodes, `ExecuteStatement`/
  `ExecuteSpecification`/`ExecutableProcedureReference`/`ExecutableStringList`/
  `ExecuteParameter`, `ExecuteAsStatement`/`RevertStatement`,
  `DeclareTableVariableStatement`, `CreateTableStatement`, `SelectStatement.Into`,
  `VariableTableReference`, `DropTableStatement`, `TruncateTableStatement`,
  `UseStatement`, `PredicateSetStatement` (option flags),
  `SetRowCountStatement`, `SetCommandStatement`/`GeneralSetCommand`,
  `SetTransactionIsolationLevelStatement`, `SetIdentityInsertStatement`,
  `SetStatisticsStatement`, `SetTextSizeStatement`, `CreateProcedureStatement`,
  `CreateOrAlterProcedureStatement`, `AlterProcedureStatement`, and
  `ExecuteAsProcedureOption`/`ExecuteAsClause`.

### Preserved Behavior / Verification

- Documentation-only change: no Dynamic SQL Generator, Analyzer, Analysis
  Model, legacy generator, test project/test file, or diagnostic runner file
  was created, modified, deleted, or run. No SQL was executed and no database
  was accessed (scope semantics were verified from documentation and static
  AST inspection only). No build was required/performed.
- AST verification used an external temporary PowerShell/ScriptDom harness
  outside the repository with the installed package
  `Microsoft.SqlServer.TransactSql.ScriptDom` `180.154.0`
  (`TSql160Parser(initialQuotedIdentifiers: true)`); it only parsed snippets
  and reflected node types/properties. The temporary harness directory was
  removed after the review, leaving no repository test/diagnostic artifacts.
- Existing architecture/compatibility decisions remain in force; Section 8A
  adds fail-closed gates and documented gaps without changing the Analysis
  Model contract, Analyzer, or legacy APIs.

## 2026-12-19 — Dynamic SQL Generator architecture and technical design (documentation only)

### Changes

- Created `Docs/Ai/DYNAMIC_SQL_GENERATOR_ARCHITECTURE.md` with 16 sections
  covering architecture overview; assessment of existing `Generation/` code;
  generator responsibilities as logical stages; input contract and
  source-correspondence validation; generation modes (Mode A Preserve
  Semantics initial, Mode B Parameter-Dependent Query Construction deferred,
  Mode C Explicit Optimization deferred); hybrid preservation-first SQL
  reconstruction strategy; parameter/SQL safety; eligibility/safety gates and
  construct behavior matrix; SQL assembly and reparse validation; output and
  diagnostics contract; unsupported constructs/limitations; C# Code Generator
  compatibility; performance considerations; proposed folder structure;
  implementation phases/dependencies; and decisions/alternatives with
  approval-required items.
- Updated `Docs/Ai/PROJECT_CONTEXT.md` to link the architecture document and
  note that existing `Generation/` classes are legacy wrappers not consuming
  the analysis model.
- Updated this changelog.

### Findings driving the design

- Existing `StoredProcedureDynamicSqlGenerator` consumes legacy
  `SqlParseResult`, wraps the whole body, hard-codes `@SQL`, unconditionally
  rewrites `RETURN`, and has no analysis-model input, eligibility gates,
  diagnostics, or output reparse; `StoredProcedureDynamicSqlGeneratorOld` is a
  deprecated dead end (including a pre-existing nullable warning);
  `DynamicSqlGenerator` ignores `IsOutput`, lacks validation/source context,
  and conflicts by name with a future public entry point; `DynamicSqlBuilder`
  is entirely commented out.
- The Analysis Model lacks raw script text, procedure wrapper/body boundaries,
  and `RETURN` metadata; the proposed request supplies only source/procedure
  metadata not duplicated in the model, and `RETURN` initially requires
  manual review.

### Preserved Behavior / Verification

- Documentation-only change: no production classes, Analyzer, Analysis Model,
  legacy generator, test file, or diagnostic runner was created, modified,
  deleted, or run. No SQL was executed and no database was accessed. No
  build was required.
- Legacy generation/parsing public APIs remain unchanged; the future design
  uses new separate `Generation/DynamicSql` and `Models/DynamicSql` namespaces
  and leaves `SqlJoinUsageAnalysisResult` and report models untouched.

## 2026-12-19 — Analysis model readiness review and localized DML model completion

### Findings

- A readiness review of the reusable analysis model
  (`SqlJoinUsageAnalysisResult` and related scope/predicate/fragment/parameter/
  DML/JOIN types/collectors) for future Dynamic SQL and C# code generators found
  the model largely adequate, with several concrete gaps:
  - scopes had no root source offsets, so generators could not locate a scope
    in the analyzed script without re-walking the AST;
  - table sources/JOIN entries did not expose written identifiers (schema
    qualification was lost from `SqlJoinInfo`);
  - UPDATE `FunctionCallSetClause` (for example XML `column.modify(...)`) was
    ignored by SET-column extraction, JOIN usage analysis, and parameter usage
    analysis;
  - UPDATE/DELETE table-variable targets (`VariableTableReference`) produced
    empty DML target metadata, no scope table/exposed-name entry, no target
    parameter usage, and no partial-analysis signal;
  - `Other` leaf predicates used the same fragment status as known predicate
    shapes, so unrecognized predicate forms could look `FullyAnalyzed`;
  - generator-facing safety/status/limit semantics were spread across docs with
    no single consumer contract, and `Docs/Ai/PROJECT_CONTEXT.md` was absent.
- `OuterReferencedAliases` semantics were confirmed as direct-only: qualifiers
  directly referenced in the scope's own column references that match enclosing
  scope exposed aliases and are not shadowed locally. References inside nested
  scopes are attributed to those scopes and are not propagated transitively;
  direct references to any enclosing ancestor (including a grandparent) are
  recorded. No code change was needed beyond documenting the exact semantics.

### Changes

- **Query scopes:** added `StartOffset` and `FragmentLength` to
  `SqlQueryScopeInfo` (and collector `ScopeBuilder`), populated from the
  registered root specification (`QuerySpecification`, `UpdateSpecification`,
  or `DeleteSpecification`).
- **Table identifiers:** added `TableIdentifiers` to `SqlScopeTableInfo`,
  `SqlJoinInfo`, and `SqlJoinReportEntry`; populated in
  `ScopeTableCollectorVisitor`, `SqlJoinUsageAnalyzer` join resolution, DML
  target insertion, and mirrored through `SqlJoinReportBuilder`. XML docs
  describe what is recorded for named/TVF/table-variable/derived/other sources.
- **Function-call SET clauses:** `GetSetClauseColumns` now recognizes
  `FunctionCallSetClause` and records dotted call-target identifiers (when the
  call target is a `MultiPartIdentifierCallTarget`); added
  `SqlDataModificationInfo.HasFunctionCallSetClauses` and
  `HasUnresolvedSetClauseColumns`. Function-call SET arguments are analyzed for
  JOIN usage (`IsUsedInSet`) and parameter usage (`Clause = Set`); any
  function-call SET clause marks the scope `PartiallyAnalyzed`. Unresolved call
  targets are flagged for manual review/preservation.
- **Table-variable DML targets:** `ResolveDmlTarget` now supports
  `VariableTableReference`, producing `TargetTableName = "@t"`,
  `TargetIdentifiers = ["@t"]`, `TargetSourceKind = TableVariable`,
  `IsTargetAliasResolved = false`; added
  `SqlDataModificationInfo.TargetSourceKind`. Table-variable targets are added
  to scope `Tables` (without duplicating existing FROM entries), exposed as
  names for subquery/correlation visibility, collected as parameter usages
  (`Clause = Other`), and mark the scope `PartiallyAnalyzed`.
- **Predicates/fragments:** `SqlPredicateAnalyzer` now marks `Other` leaf
  predicate fragments `RequiresManualReview`/`Low` (unqualified-column
  ambiguity still takes precedence as `Ambiguous`/`Low`).
- **Documentation:** created `Docs/Ai/PROJECT_CONTEXT.md` and
  `Docs/Ai/ANALYSIS_MODEL_CODE_GENERATION_CONTRACT.md` (ten sections covering
  entry points, safety invariants, status/confidence, scopes, JOINs,
  predicates/fragments, UPDATE/DELETE/SET, parameters/parameterization,
  consumer checklist, and deferred gaps). Updated
  `Docs/Ai/JOIN_USAGE_ANALYSIS.md`, `Docs/Ai/JOIN_USAGE_ANALYSIS_GUIDE.md`,
  `Docs/Ai/DATABASE_DATA_DICTIONARY.md`, and this changelog.

### Preserved Behavior

- Existing SELECT alias/qualifier/shadowing, own-ON vs other-ON usage,
  derived-table correlation, DML target matching, and report one-to-one
  mapping semantics are unchanged.
- Optional-predicate detection remains restricted to the direct non-negated
  `@p IS NULL OR ...` pattern; no predicate/fragment removal was introduced,
  and `NOT` suppression is unchanged.
- Scope status precedence is unchanged; new signals only feed the existing
  precedence pipeline (for example an unqualified-column `Ambiguous` scope
  still wins over a table-variable/DML partial signal).
- Analysis model remains independent of report models; no database changes,
  SQL execution, or automatic rewriting were introduced.

### Verification

- Built `GenerateDynamicSql/GenerateDynamicSql.csproj` with `dotnet build`
  (output to a temporary directory): **0 errors**; only the two pre-existing
  `CS8602` warnings in `Generation/StoredProcedureDynamicSqlGenerator.cs`
  (lines 162 and 216).
- Ran a temporary external harness outside the repository referencing the
  built `GenerateDynamicSql.dll` and ScriptDom `180.154.0`: **89 checks passed,
  0 failed**, covering SELECT/JOIN/report preservation, UPDATE SET RHS usage,
  function-call SET columns/flags/usage/status, table-variable UPDATE and both
  DELETE forms, table-variable target with FROM alias, `Other` predicate
  manual-review status, optional-predicate behavior, multi-level outer
  references (direct-only), alias shadowing, and MERGE manual review.
- Temporary external harness/build outputs were removed afterward; no test
  files, test-project files, or diagnostic runners were created, modified,
  deleted, or run. No SQL was executed and no database was accessed.
- Tracked build artifacts were restored to their committed state
  (`git checkout -- GenerateDynamicSql/bin/Debug/net8.0/GenerateDynamicSql.dll
  GenerateDynamicSql/bin/Debug/net8.0/GenerateDynamicSql.pdb`).

### Documented Limitations (not implemented)

- Full MERGE analysis, INSERT target/column metadata, `OUTPUT` clauses, comma
  joins, parenthesized join groups, and non-named/non-derived table-source
  internals remain unimplemented/partial as before.
- `FunctionCallSetClause` support is conservative metadata/usage/flag only; it
  does not model mutator semantics (e.g., XML method behavior), evaluation
  order, return types, or expression call targets.
- Table-variable targets are modeled for metadata/usage, but table-variable
  body column schemas are not modeled.
- DML target resolution covers named table references and table-variable
  references only; other target forms retain empty/default metadata.
- Unqualified columns, CTE/UNION lineage, dynamic SQL strings, and
  case-sensitive collations remain unmodeled/ambiguous per existing docs.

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
