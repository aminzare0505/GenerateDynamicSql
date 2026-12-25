# Dynamic SQL Generator — Architecture and Technical Design

Last updated: 2026-12-21

Status: **Phase 1 (Mode A, preservation-only) implemented 2026-12-20;
hardening review applied 2026-12-20.** `DynamicSqlGenerationPipeline` and its
public contracts implement the design in this document (initial release:
Mode A only). Mode B, Mode C, and the future C# Code Generator remain
proposed/deferred. The Analyzer, Analysis Model, and legacy generator/parsing
APIs are unchanged. Sections below retain the approved design rationale,
including the 2026-12-20 execution-scope feasibility review and conservative
preserve-semantics eligibility rules (Section 8A); Section 17 records the
Phase 1 hardening findings and fixes. For implemented API usage, see
`Docs/Ai/DYNAMIC_SQL_GENERATOR_USAGE.md`; for product-level vision, platform
strategy, development priority, Build Only vs Build & Execute, future
standalone-query/C# requirements, and the product roadmap, see
`Docs/Ai/GENERATE_DYNAMIC_SQL_PRODUCT_ARCHITECTURE.md`. This document remains
the technical design for the stored-procedure Dynamic SQL Generator; future
product Phase 2 optional-predicate work must be reconciled with the deferred
Mode B design below before implementation.

Related documents:

- `Docs/Ai/PROJECT_CONTEXT.md` — repository orientation and working rules.
- `Docs/Ai/DYNAMIC_SQL_GENERATOR_USAGE.md` — concise developer usage guide for
  the implemented Phase 1 generator (API, request, gates, parameter transfer,
  body preservation, diagnostics, validation guarantees/limitations).
- `Docs/Ai/ANALYSIS_MODEL_CODE_GENERATION_CONTRACT.md` — generator-facing
  analysis-model contract, safety invariants, and documented gaps.
- `Docs/Ai/JOIN_USAGE_ANALYSIS.md` — analyzer/model semantics, limitations,
  and performance notes.
- `Docs/Ai/CHANGELOG.md` — change history.

Labels used below:

- **Existing** — present in the repository before the Phase 1 implementation.
- **Implemented** — present in the repository for Phase 1 (Mode A,
  preservation-only, 2026-12-20).
- **Proposed** — design to be implemented in a future task.
- **Safe decision** — follows from project rules and the analysis contract.
- **Approval-required** — a public API/product decision to confirm before
  implementation; none blocks this document.
- **Deferred** — explicitly outside the initial implementation.

## 1. Architecture Overview

The generator transforms an analyzed SQL Server stored procedure into a
parameterized Dynamic SQL representation (`sp_executesql`) while preserving
SQL semantics. The Analyzer and Analysis Model remain unchanged and do not
depend on the Generator. **Phase 1 (Mode A) is implemented** in
`Generation/DynamicSql/` with public contracts in `Models/DynamicSql/` and
`Models/Results/DynamicSql/`; the stages below map to
`DynamicSqlGenerationPipeline` and internal components. See
`Docs/Ai/DYNAMIC_SQL_GENERATOR_USAGE.md` for implemented behavior.

```text
Stored procedure SQL + Analysis Model snapshot + StoredProcedure metadata
                    |
                    v
     DynamicSqlGenerationPipeline (public orchestrator)
                    |
   1 input validation
   2 analysis-model validation
   3 eligibility assessment (analysis status + execution-scope gates, Section 8A)
   4 SQL structure planning
   5 fragment selection / preservation
   6 parameter declaration and binding planning
   7 SQL assembly
   8 output validation (reparse only; never execute)
   9 diagnostics and warnings aggregation
                    |
                    v
         DynamicSqlGenerationResult
```

Non-negotiable architectural principles (**safe decisions**):

1. **The Analysis Model is the primary semantic input.** The generator
   consumes `SqlJoinUsageAnalysisResult` (and child model types) directly.
   It never consumes `SqlJoinReport`/`SqlJoinReportEntry` and never invokes
   the Analyzer to complete missing metadata.
2. **Preservation first.** Untouched SQL is copied from `OriginalScript` by
   validated spans; generated wrapper/SQL is trusted template text.
3. **No implicit removal or rewrite.** `IsPotentialRemovalCandidate`,
   `CanBecomeOptional`, `CanMakePredicateOptional`, unused flags, and
   `RequiresManualReview` are signals, not permission to delete or rewrite
   SQL. All transformations are explicit, authorized, and proven.
4. **Fail closed.** Partial, ambiguous, unsupported, or unknown analysis is
   preserved with warnings or rejected/manual-review; never silently treated
   as fully supported. Execution-scope eligibility (Section 8A) is a separate
   hard gate: the Analysis Model alone is not sufficient for scope-sensitive
   constructs or complete parameter closure, so the generator performs a
   full-source AST eligibility/closure scan that can only narrow eligibility.
5. **All runtime values stay parameterized.** Only generator-emitted trusted
   SQL text (from preserved spans or templates) is written to dynamic SQL
   literals; parameter values are never concatenated.
6. **Never execute SQL or access a database.** Validation is syntactic
   (ScriptDom `TSql160Parser`) plus structural invariants.
7. **Legacy APIs are retained.** Existing `Generation/*`, `Parsing/*`, and
   `Models/*` public behavior stays unchanged. The new generator lives in a
   separate namespace/folder with new types.

## 2. Existing Implementation Assessment

**Existing** generation-related code in `GenerateDynamicSql/Generation/`:

| File | Existing behavior | Assessment |
| --- | --- | --- |
| `StoredProcedureDynamicSqlGenerator.cs` (`StoredProcedureDynamicSqlGenerator`) | Input is legacy `SqlParseResult` (from `Parsing/SqlScriptParser`). Splits `OriginalScript` into `header`/`body`/`suffix` by `SqlBodyStartOffset`/`SqlBodyLength`; wraps the whole body in `DECLARE @SQL NVARCHAR(MAX); SET @SQL = N'<escaped body>'; EXEC sys.sp_executesql @SQL [, N'<defs>', bindings];`; detects `RETURN` with `SqlReturnStatementDetector` and rewrites every `RETURN` via `SqlReturnStatementRewriter` to set `@__GeneratedReturnValue` (an added `INT OUTPUT` binding), then appends `RETURN @__GeneratedReturnValue;`; emits `header + generated + suffix`. | **Not suitable as the new generator.** Does not consume the Analysis Model at all; no eligibility gates, diagnostics, output reparse, or analysis-gap handling; hard-coded `@SQL` name can collide with user variables (only the return variable is collision-checked); parameter metadata comes from the legacy extractor; alters `RETURN` semantics-sensitive syntax unconditionally; embeds the entire body as one `N'...'` literal without large-script strategy. Useful precedent only for wrapper/body-offset concept. |
| `StoredProcedureDynamicSqlGeneratorOld` (same file) | Older duplicate; throws `NotSupportedException` on `RETURN`; uses `parseResult.ParameterResolution.IsValid` without null check (pre-existing `CS8602` warning, line 216). | **Legacy dead end.** Retain for API compatibility; do not extend. Candidate for `[Obsolete]`/removal only with approval. |
| `DynamicSqlGenerator.cs` (`DynamicSqlGenerator`) | Input is a raw `sqlBody` string plus `IReadOnlyList<SqlParameterDefinition>`; returns `DynamicSqlResult` containing full wrapper SQL and definition/binding strings. Wraps with `@SQL`; ignores `SqlParameterDefinition.IsOutput` in both definitions and bindings; no validation, analysis, or reparse. | **Not suitable.** No Analysis Model, no OUTPUT handling, no gates/diagnostics, no source metadata; naming also collides with the planned future public type. Retain unchanged. |
| `DynamicSqlBuilder.cs` (`DynamicSqlBuilder`) | Entire file content is commented-out prototype code; no live members. | **Dead code.** Not reusable; leave untouched; removal only with approval. |

Supporting **existing** legacy parsing utilities (separate from the Analysis
Model): `Parsing/SqlScriptParser`, `SqlBodyExtractor`, `SqlParameterExtractor`,
`SqlVariableDiscovery`, `SqlParameterResolver`, `AdditionalParameterParser`,
`SqlReturnStatementDetector`, `SqlReturnStatementRewriter`. They produce
`SqlParseResult`/`SqlParameterDefinition`/`DynamicSqlResult`. They predate the
Analysis Model, duplicate parts of parameter/variable discovery, and do not
track scopes, predicates, fragments, or analysis status. They remain for
legacy APIs only; the new generator must not use `SqlParseResult` as its main
input.

**Current repository architecture**: the Analysis Model
(`Models/Join/*`, `Models/Results/Join/SqlJoinUsageAnalysisResult.cs`,
`Analysis/Join/*`, `Pipelines/SqlJoinAnalysisPipeline.cs`,
`Builders/SqlJoinReportBuilder.cs`) is the only semantic source for the
future generator. `SqlJoinUsageAnalysisResult` provides `QueryScopes`,
`Joins`, `DataModifications`, `Predicates`, `Fragments`, and `Parameters`
(types, defaults, OUTPUT, nullability, usages, dependencies, status,
confidence). It does **not** expose the original script text, procedure
wrapper/body boundaries, variable declarations as raw AST, or RETURN
statements.

**Responsibilities currently mixed** in the legacy generators: offset
slicing, body extraction, parameter declaration/binding text formatting,
name allocation, RETURN rewrite, escaping, wrapper generation, and script
assembly are all inside one method, with no separated validation, planning,
eligibility, or output validation.

**Retain / replace / extend**:

- Retain unchanged: all existing public APIs, Analyzer, Analysis Model,
  legacy parsing/generation classes, pipeline, report models.
- Replace for the new path only: whole-body wrapper generation and ad-hoc
  validation are replaced by a staged, validation-gated pipeline (Sections
  3–10).
- Extend later by adding new namespaces/files (Section 14), not by changing
  existing signatures. No existing public API is broken.

## 3. Generator Responsibilities

**Proposed safe decision:** the nine required responsibilities are **logical
stages of one pipeline**, implemented as a small set of **internal stateless
components** (static classes or internal sealed stateless services), not
public stage interfaces or a DI framework. Each stage has an explicit
input → output contract and runs without invoking the Analyzer; each can be
tested independently with a captured `SqlJoinUsageAnalysisResult` plus
request/plan inputs. Only the pipeline entry point and request/options/result
models are public.

| Stage | Component (internal) | Responsibility | Does not do |
| --- | --- | --- | --- |
| 1 Input validation | `DynamicSqlInputValidator` | Validate request, original SQL non-empty, required procedure metadata, options legal for current release, no unsupported optimization requests, generated-name prefix valid. | No parsing, no model mutation. |
| 2 Analysis Model validation | `DynamicSqlAnalysisValidator` | Validate model internal integrity (unique IDs, parent/child scope consistency, predicate parent chains, fragment/predicate linkage, parameter usage references, offset bounds inside `OriginalScript`) and verify correspondence between `OriginalScript`/metadata and the analysis snapshot (Section 4). | Does not re-run the Analyzer or repair missing metadata. |
| 3 Eligibility assessment | `DynamicSqlEligibilityEvaluator` | Compute eligibility (`Ready`, `ReadyWithWarnings`, `RequiresManualReview`, `Rejected`) from model status/confidence/construct signals, request options, and validation findings. | Never changes options; cannot waive hard gates. |
| 4 Structure planning | `DynamicSqlStructurePlanner` | Build an immutable plan from validated request + analysis: statement/scope tree, procedure body span, preserved vs. transformed region plan, wrapper intent, source ordering. No text assembly. | Does not synthesize SQL text. |
| 5 Fragment selection/preservation | `DynamicSqlFragmentSelector` | Default: select **all** fragments/scopes for verbatim preservation. Only for Mode B (future) evaluate explicitly authorized candidate transformations; reject/flag anything unproven. Never drops fragments implicitly. | No default removal; no optimization. |
| 6 Parameter planning | `DynamicSqlParameterPlanner` | Compute dynamic-SQL parameter definitions/bindings and name assignments from `Analysis.Parameters`/usages/fragment references; validate declarations, types, duplicate names, OUTPUT, collision-free generated variable names, and parameter closure (Section 7). | Never reads runtime values; never concatenates values. |
| 7 SQL assembly | `DynamicSqlAssembler` | Emit deterministic generated script: preserved original spans + wrapper + parameter declarations/bindings + (future) authorized constant fragment edits. Uses `StringBuilder` and validated slices. | No database access; no execution; no unvalidated splice points. |
| 8 Output validation | `DynamicSqlOutputValidator` | Reparse final script with `TSql160Parser` (`initialQuotedIdentifiers: true`); verify structural and parameter-binding invariants; for Mode A parse the embedded dynamic SQL text; verify preserved spans are byte-identical to source; verify transforms only touch planned spans; check no undeclared/unbound variable escapes. | Reparse is not semantic proof; never executes SQL. |
| 9 Diagnostics/warnings | `DynamicSqlDiagnosticsBuilder` | Cross-cutting collector used by all stages; produces structured diagnostics, manual-review items, unsupported-construct entries. Aggregation is part of pipeline, not a separate pass after SQL is returned. | No suppression of errors; `GeneratedSql` is null on non-success statuses. |

If a stage produces an error earlier, later stages still run only when their
inputs exist; the pipeline short-circuits eligibility `Rejected`/
`RequiresManualReview` decisions before assembly. No extra stage components
are proposed beyond the table above.

## 4. Proposed Input Contract

**Safe decisions:**

- Primary input is a **dedicated generation request** that contains the
  analysis result, original stored procedure SQL, minimal procedure metadata,
  and options. It is not the raw `TSqlFragment` (which would let the generator
  read unmodeled AST data and tie it to parser state) and not `SqlParseResult`.
- Request/options are immutable (`init`-only, required members, no mutable
  collections assumptions).
- Do not duplicate data available in the model: parameter declarations,
  defaults, types, usages, dependencies, scope/predicate/fragment text and
  offsets, join usage, DML metadata, and analysis status/confidence all come
  from `Analysis`. The request adds only source-level data the model lacks.

### Proposed public API shape

```csharp
namespace GenerateDynamicSql.Generation.DynamicSql;

public sealed class DynamicSqlGenerationPipeline
{
    public DynamicSqlGenerationResult Generate(
        DynamicSqlGenerationRequest request);
}

namespace GenerateDynamicSql.Models.DynamicSql;

public sealed class DynamicSqlGenerationRequest
{
    public required string OriginalScript { get; init; }
    public required SqlJoinUsageAnalysisResult Analysis { get; init; }
    public required DynamicSqlStoredProcedureInfo Procedure { get; init; }
    public required DynamicSqlGenerationOptions Options { get; init; }
}

public sealed class DynamicSqlStoredProcedureInfo
{
    public required string ProcedureName { get; init; }
    public string? SchemaName { get; init; }
    public required int BodyStartOffset { get; init; }
    public required int BodyLength { get; init; }
    public string? ExpectedSourceHash { get; init; } // optional SHA-256 hex
    // Added by Section 8A scope review (approval-required): creation-time
    // module SET options from catalog metadata; null = unknown -> manual review.
    public bool? AnsiNullsOn { get; init; }
    public bool? QuotedIdentifierOn { get; init; }
}
```

(The exact namespace/type names are approval-required naming decisions, but
the shape and separation are recommended; a separate request type avoids
compiling options/policies into the Analysis Model.)

### Input details

- `OriginalScript` — full stored procedure script text as analyzed (header +
  body + suffix). Preserved header/suffix are copied byte-for-byte from it.
- `Analysis` — the complete `SqlJoinUsageAnalysisResult` snapshot for that
  script. Treated as read-only; never mutated. `SqlJoinReport` is not accepted.
- `Procedure` — procedure identity and body span (from which header/suffix
  are derived). `ExpectedSourceHash`, when supplied, is the caller's SHA-256
  over `OriginalScript`; it detects accidental script changes between request
  creation and generation but cannot cryptographically tie an arbitrary
  analysis object to a script because the analyzer does not emit a hash.
  `AnsiNullsOn`/`QuotedIdentifierOn` are **proposed additions from the
  Section 8A execution-scope review**, supplied by the caller from database
  catalog metadata (they are captured at procedure creation and are not
  recoverable from the script or Analysis Model); `null` means unknown and
  causes `RequiresManualReview` for initial Mode A.
- `Options` (**proposed**): `Mode` (`PreserveSemantics` initially; Mode B
  options added later), `ValidateOutput` (always true in practice; no opt-out
  exposed), `ChunkLargeSqlLiterals` (default true), `IncludeSourceMappings`
  (default true/false pending approval), generated-variable prefix (default
  `@__GDS_`), `CallerPermissionsVerified` (Section 8A proposed addition;
  default `false`; explicit operator acknowledgement that callers have the
  permissions the dynamic batch will require because ownership chaining does
  not apply to dynamic SQL), and optional future
  `SelectedOptionalPredicateIds` for Mode B. Options may narrow generation
  but may not bypass validation, eligibility, or safety gates.

### Verifying analysis corresponds to original SQL

**Safe decision:** `DynamicSqlAnalysisValidator` verifies correspondence
without running the Analyzer:

1. **Bounds:** `BodyStartOffset`/`BodyLength` and every scope
   `StartOffset`/`FragmentLength`, predicate fragment span, and parameter
   usage offset lie within `OriginalScript`; positive lengths where required.
2. **Reparse validation of the source:** parse `OriginalScript` with
   `TSql160Parser(initialQuotedIdentifiers: true)`. Require no parse errors
   (analysis cannot be trustworthy on invalid SQL), a single stored procedure
   wrapper, and that the procedure body statement list occupies exactly the
   supplied `BodyStartOffset`/`BodyLength` and that `ProcedureName`/schema
   match the parsed procedure header.
3. **Scope anchors:** for every `SqlQueryScopeInfo`, the source range at
   `StartOffset`/`FragmentLength` must correspond to a
   `QuerySpecification`/`UpdateSpecification`/`DeleteSpecification` of the
   matching `QueryKind` with compatible `StatementKind` context in the parsed
   original script; parent/child scope spans must be nested or contained as
   the model claims. If any scope cannot be anchored, reject/manual-review.
4. **Fragment/predicate anchors:** every predicate's fragment span must resolve
   to an expression node within its scope or JOIN ON/WHERE/HAVING clause, and
   parent/child predicate spans must be consistent (contained/ordered).
5. **Model referential integrity:** unique scope/predicate/fragment IDs;
   `ParentScopeId`/`ChildScopeIds` symmetric; predicate `ParentPredicateId`
   chains acyclic; predicate `Fragment.FragmentId` exists in `Fragments` and
   matches scope; parameter usage `ScopeId`/`PredicateId`/`FragmentId` resolve;
   required non-null members present; `OriginalScript` and model are
   internally consistent. No "best effort" repair of malformed models.
6. `ExpectedSourceHash` (when present) must equal SHA-256 of `OriginalScript`;
   mismatch is `Rejected`.

Structural reparse is a **correspondence/validation** step, not a substitute
analysis: the generator must not derive missing semantic metadata (schema,
types, dependencies, lineage) from it. If the checks cannot establish
correspondence for a construct, fail closed (`RequiresManualReview` or
`Rejected`).

## 5. Generation Modes

**Proposed safe decision:** mode selection is an explicit request option; the
generator never infers an optimization mode from analysis flags.

### Mode A — Preserve Semantics (initial release)

- Default and only mode recommended for the first implementation.
- **Whole-body only (Section 8A):** the request body span must be the complete
  `StatementList` of a single procedure wrapper; partial-body extraction and
  splitting are out of scope. Recognition of scope-sensitive constructs
  (identity/rowcount/error/module functions, variables/parameters,
  temp/table/cursor objects, control flow, transactions, SET options,
  permissions) and the corresponding fail-closed eligibility gates are defined
  in Section 8A and take precedence over the generic preserving rules.
- Preserves the original procedure behavior: no JOIN removal, no predicate
  removal, no Boolean logic change, no NULL/three-valued-logic change, no JOIN
  type changes, no parameter reordering/dropping, no clause reordering.
- The whole procedure body remains one dynamic SQL batch; every statement,
  clause, comment, hint, and unsupported construct stays verbatim in the
  embedded SQL text. Original header/suffix are preserved verbatim.
- Parameters referenced by the dynamic batch are declared/bound to
  `sp_executesql`; `OUTPUT` modifiers preserved (Section 7).
- Eligibility may be `Ready`, `ReadyWithWarnings` (preserved partial/opaque
  constructs with all safety checks passing), `RequiresManualReview`
  (constructs/states that make parameter closure or semantics unsafe, such as
  `RETURN` statements or `Unsupported` analysis), or `Rejected`.
- `RETURN` handling: the existing generator's automatic `RETURN` rewrite is
  **not** carried forward automatically. The Analysis Model does not model
  `RETURN`; if source validation finds a `RETURN` statement in the body,
  initial Mode A returns `RequiresManualReview` (no SQL) unless a future
  analyzed model/validated policy is added. This is a documented gap, not a
  silent rewrite.
- Output validation reparse remains mandatory.

### Mode B — Parameter-Dependent Query Construction (deferred to a later phase)

Purpose: generate dynamic SQL that conditionally includes selected predicate
fragments based on parameter values for patterns such as
`(@CategoryId IS NULL OR p.CategoryId = @CategoryId)`.

**Safe rules for Mode B when implemented later:**

- Optionality flags are candidate signals only. The Generator must
  independently validate the complete Boolean expression from the predicate
  tree/parsed source; never remove based solely on `CanBecomeOptional`,
  `CanMakePredicateOptional`, or text matching.
- Only explicitly selected, authorized fragment/predicate IDs are eligible
  (`SelectedOptionalPredicateIds` or equivalent). Unselected candidates remain
  unchanged.
- Automatic eligibility is limited to fully analyzed (`FullyAnalyzed`/`High`),
  non-negated (including no negated ancestor), parenthesization-explicit
  forms that match the recognized `@p IS NULL OR <predicate referencing the
  same parameter directly>` pattern, with no nested-scope/outer-reference
  ambiguity. All other shapes — `NULL = @p`, `NOT`, nested OR, compound sides,
  correlated subqueries, partial/ambiguous/Other fragments — are preserved or
  manual-review; never guessed.
- Boolean precedence/parentheses must be preserved in any conditional
  assembly; unrelated conjuncts must remain unchanged.
- Three-valued logic must be preserved for both `@p IS NULL` and non-null
  values, including UNKNOWN results of the retained predicate.
- Value parameters remain bound in every variant; generated conditional
  construction uses only compile-time constant generated SQL fragments (or
  complete static SQL variants), never concatenated parameter values.
- Each generated variant must have a complete, self-consistent parameter
  declaration/binding set; no reliance on undeclared or extra unused
  parameters. Any variant failing validation becomes `RequiresManualReview`.
- When SQL clause structure would become invalid by omitting a predicate
  (e.g., the entire `WHERE`/`HAVING`/`ON` condition), the generator must emit
  a semantics-preserving true condition (`WHERE 1 = 1`-style, exact form
  validated) or reject that candidate; it must not emit malformed clauses.

### Mode C — Explicit Optimization (deferred; not in initial release)

- Semantics-changing optimization (JOIN elimination, predicate simplification,
  general Boolean rewriting, reordering) is a separate planning concern, not
  an implicit by-product of Mode A/B.
- No automatic JOIN removal, predicate removal, or optimizer hints. If ever
  added, it must be an explicit opt-in mode with allowlisted transforms,
  reviewed proofs, analysis gates, and output validation. Do not expose the
  mode before it is implemented; requesting an unimplemented mode/option is
  `Rejected`.

**Recommended scope:** implement Mode A first (with validation, eligibility,
diagnostics, parameter safety, output reparse). Implement Mode B only after
Mode A is complete and reviewed, and only with explicit authorization. Keep
Mode C deferred. **Approval-required:** confirm that Mode B is deferred and
that the initial release omits Mode C entirely.

## 6. SQL Reconstruction Strategy

**Proposed safe decision: Approach C — Hybrid preservation-first
reconstruction.** Original source text is canonical; reconstruction is
limited to validated, explicitly planned edits and fresh generated wrapper
text. Full AST re-rendering or raw offset concatenation alone are rejected.

| Approach | Advantages | Disadvantages / SQL risks |
| --- | --- | --- |
| A. Original SQL fragment preservation via offsets | Preserves exact original text: comments, hints, whitespace, unsupported syntax, CTE/UNION wrappers, non-named sources. Low complexity for preservation-only Mode A. | Offsets are locators, not ownership: scope offsets cover only the root specification, not procedure wrapper/CTE/UNION/statement text; predicate trees unwrap parentheses; fragment spans may nest/overlap. Blind concatenation/splicing can break tokens, parentheses, comments, or statement boundaries. |
| B. ScriptDom AST-based reconstruction | Structured clause manipulation makes Mode B/optimizations easier in principle; reuses `Sql160ScriptGenerator`. | Re-rendering can normalize/alter text and formatting, lose comments/opaque syntax, and omit nodes current visitors do not model; requires complete AST coverage; parser/generator coverage limits and maintenance cost are high; analysis model does not describe all AST nodes; risky for preservation-only mode. |
| C. Hybrid (recommended) | Preserves every unmodified byte from original SQL; only explicit, fully validated regions are replaced/inserted; generated wrapper is template text; final output is reparsed. Supports gradual extension. | Must enforce span validation, non-overlap, token boundaries, parenthesization, and output validation carefully; implementation discipline required (all enforced by stages 4–8). |

### Concrete reconstruction rules (future implementation)

- **Baseline Mode A:** no predicate/fragment edits at all. Preserve
  `OriginalScript[0..BodyStartOffset)` (header) and
  `OriginalScript[BodyStartOffset+BodyLength..]` (suffix) byte-for-byte.
  The dynamic SQL text is exactly the original body slice. Fresh text is
  emitted only for the dynamic execution wrapper and parameter
  declarations/bindings.
- **Nested scopes/CTEs/UNION:** never splice across a scope boundary or
  assume a parent span owns child text. Preservation copies the whole body;
  any future fragment edit must be confined to one validated fragment span in
  one scope, with child scope content preserved inside it.
- **Parentheses/precedence:** the predicate tree unwraps parentheses; any
  future rewrite (Mode B) must re-parenthesize using validated tree structure
  and original precedence, never by text-substring heuristics. In Mode A no
  predicate text changes.
- **Whitespace/comments/statement boundaries:** untouched spans are copied
  verbatim; inserted text must include necessary separators/semicolons and
  must not split comments or string literals. Cut points must be validated
  token/node boundaries from parsing, not arbitrary character indices.
- **Overlapping fragments:** the planner builds sorted, validated spans and
  rejects/manual-reviews any edit set with overlaps or partial overlaps;
  nested shared spans are preserved, never independently rewritten.
- **Literal embedding:** the body is embedded as trusted SQL text in
  `N'...'`; single quotes escaped (`'` → `''`) and any escaping applied per
  chunk without splitting escape pairs. Large bodies are split into adjacent
  constant literals at 4000 UTF-16 code units, backing off one code unit at a
  surrogate-pair boundary; only generator-emitted constant text is
  concatenated, never parameter values. **Truncation safety:** SQL Server
  derives concatenation result types from operands, so a chain of bounded
  non-MAX national literals can be capped/truncated before assignment even
  when the destination is `NVARCHAR(MAX)`. The first literal is therefore
  wrapped as `CAST(N'chunk1' AS NVARCHAR(MAX))` followed by `+ N'chunk2' ...`,
  making every left-associative intermediate result `NVARCHAR(MAX)`.
  Parameter-definition text uses the same max-typed literal expression, but
  because `EXECUTE` arguments must be variables/constants rather than scalar
  expressions it is assigned to a second generated `NVARCHAR(MAX)` variable
  and that variable is passed to `sys.sp_executesql`. The assembled script is
  reparsed and the decoded literal expression must equal the original text
  byte-for-byte and be provably max-typed.
- **Source order:** assembly follows original source order; generated
  preamble replaces only the body region between validated header/suffix.
- **Reconstruction for Mode B (later):** use validated source-span
  replacements only for selected predicate fragments plus constant-literal
  conditional assembly; any fragment whose span/Boolean structure cannot be
  proven is left untouched (never reconstructed from scratch). Final output
  reparse and inner-SQL parse are mandatory.

## 7. Parameter and SQL Safety Strategy

**Sources of truth:** `SqlJoinUsageAnalysisResult.Parameters`
(`SqlParameterAnalysisInfo`), `Usages` (`SqlParameterUsageInfo`),
`ReferencedParameters` on fragments/predicates, and predicate/fragment
dependency IDs. The generator does not call legacy `SqlParameterExtractor`
or inspect runtime values.

### Parameter classes and handling

- **Procedure parameters (`ProcedureParameter`, `IsDeclared`):** these cross
  the dynamic-execution boundary and must be declared and bound in
  `sp_executesql` when referenced inside the dynamic SQL. Preserve original
  name spelling (case retained from declaration; matching case-insensitive)
  and `IsOutput`.
- **Local variables (`LocalVariable`) and table variables
  (`TableVariable`):** in Mode A the entire body remains one dynamic batch,
  so declarations and references stay together inside that batch and are not
  bound as `sp_executesql` parameters. They must not be hoisted out or split
  across the dynamic SQL literal. Any future partial-body reconstruction that
  would change their scope requires manual review/rejection.
- **Parameter closure (full-source scan required):** `SqlParameterAnalysisInfo.Usages`
  only covers the analyzed query/DML clauses; it does not cover `SET @x = ...`,
  `INSERT ... VALUES`, `IF`/`WHILE` conditions, `EXEC` arguments, `PRINT`,
  `RAISERROR`/`THROW`, `WAITFOR`, `RETURN`, `FETCH ... INTO`, cursor
  statements, or nested dynamic-SQL construction/bindings (and `SELECT @p`
  without `FROM` is not registered as a query scope). Therefore the generator
  must run the full-body AST closure scan described in Section 8A; the model
  alone cannot prove closure.
- **Reference-only entries (`ReferenceOnly`, `IsDeclared == false`):** cannot
  be declared for the dynamic batch because type metadata is absent. If such
  a variable is referenced from within the dynamic SQL and is not a
  declaration inside the batch, the generator must return
  `RequiresManualReview` (never invent a type/declaration).
- **Table-valued parameters / `OUTPUT`:** preserve `OUTPUT` in both parameter
  definition and binding (`@p <type> OUTPUT` and `@p = @p OUTPUT`). Default
  values are not copied into `sp_executesql` definitions (dynamic-SQL
  parameter definitions have no defaults); the original procedure header
  remains the source of defaults. Types not representable from structured
  metadata (e.g., unsupported/unknown parameter kinds or missing `DataType`)
  require manual review. Table-valued parameters, cursor-typed parameters, and
  user-defined type parameters need extra metadata/classification that the
  model does not currently expose; initial handling is `RequiresManualReview`
  per Section 8A.

### Declarations, bindings, and naming

- Parameter metadata comes from `SqlParameterAnalysisInfo`: `DataType`,
  `Length`, `IsMaxLength` (`MAX`), `Precision`, `Scale`, `IsOutput`,
  `IsNullable`, `DefaultValue`. Data type text is source metadata, not
  trusted executable SQL: validate it (e.g., by parsing a generated
  declaration snippet with `TSql160Parser`) before emitting; preserve
  length/MAX/precision/scale exactly. Reject malformed/unknown metadata.
- Declarations are deterministic and case-insensitively de-duplicated against
  the model; duplicate/conflicting declarations are `Rejected`. Every
  declaration has exactly one binding; bindings must match declarations
  (`@name = @name`, `OUTPUT` as required) and preserve procedure parameter
  names.
- **Generated variable names** (e.g., dynamic SQL text variable, parameter
  collection variable, future loop/return variables) use a reserved prefix
  (`@__GDS_...`) and are allocated case-insensitively against all parameter
  and variable names in the model and any validated source declaration/token
  scan. No hard-coded `@SQL` name. Name collisions are resolved by deterministic
  suffixing before assembly; unresolved collision is `Rejected`.
- **Parameter closure invariant:** every parameter/identifier referenced
  inside the generated dynamic SQL that is not declared within the dynamic
  batch must be declared and bound in `sp_executesql`; every retained
  reference must have a binding (for Mode B, per emitted variant). A
  parameter must not be dropped while still referenced. Conversely, bindings
  must not reference undeclared names. Closure failures are
  `RequiresManualReview`/`Rejected` as applicable, with output SQL withheld.
- Identity/name rules: parameter identities are names including leading `@`;
  validate identifier shape; comparisons case-insensitive. Emitted SQL uses
  declared spelling.
- **No removal of parameters:** even if a predicate referencing a parameter
  is conditionally excluded in a future Mode B variant, the outer procedure
  still declares the parameter; a variant's `sp_executesql` declaration set
  is computed from that variant's retained SQL, and the original procedure
  header is never altered beyond unmodified preservation. In Mode A nothing
  is removed.

### Prevention of SQL injection and unsafe SQL text

- All runtime/user values remain parameters. The generator never concatenates
  variable values into SQL text; it emits only (a) validated original source
  slices, (b) generated template text, and (c) parameter *identifiers*.
- Identifiers are not dynamically interpolated from user input. Any future
  dynamic identifier feature (table/column/sort column) requires a separate
  explicit allowlist/validation design; not part of this architecture's
  initial modes.
- SQL string literal embedding is only for trusted preserved SQL and uses
  correct escaping; the generator never builds `EXEC(@userInput)` or
  `EXEC('...' + @p)`. Final output reparse plus inner-SQL parse provide a
  syntax safety net; they do not replace parameterization.
- Never emit metadata text (`DefaultValue`, `DataType`, fragment `Text`) as
  executable expressions without validation; use structured fields and
  reparse declaration snippets. `SqlQueryFragmentInfo.Text` is generated by
  `Sql160ScriptGenerator` and trimmed; offsets refer to the original script,
  so the generator must not assume `Text` equals the source slice. Prefer
  original source spans for preserved text and validate equality where
  relevant.
- Missing declarations, duplicate declarations, incorrect types, and
  incorrect parameter dependencies are detected by planner validation and
  output checks; any uncertainty fails closed. Output SQL is withheld unless
  all checks pass.

## 8. Generation Eligibility Rules

**Proposed safe decision:** use generator-specific result/eligibility types
for overall generation, while reusing the model's per-element
`SqlAnalysisStatus`/`SqlAnalysisConfidence` values verbatim in diagnostics.
Eligibility is computed before planning/assembly:

```csharp
public enum DynamicSqlGenerationEligibility
{
    Ready,                  // all affected elements usable; generate
    ReadyWithWarnings,      // preserve-only paths with reviewable warnings; generate
    RequiresManualReview,   // no SQL emitted; review needed
    Rejected                // invalid input/model/contract or unsupported request
}
```

Overall result statuses remain distinct (Section 10). Hard gates are fixed:
request options cannot lower them. A single `RequiresManualReview` or
`Rejected` gate produces no `GeneratedSql`.

**Section 8A gates are additional hard gates:** every request must also pass
the execution-scope, whole-body invariant, module SET-option, and
permission-verification gates in Section 8A before the analysis-status rules
below are applied. A known scope-induced semantic change is always
`RequiresManualReview` (never downgraded to a warning); warnings are reserved
for constructs preserved by the whole-body invariant and for preserved
partial/opaque analysis. Eligible scope-sensitive constructs are recorded in
Section 8A's construct inventory and decision table.

### Base rules

- **Request/input/model validity:** null/empty script, non-procedure input,
  invalid body span, parse errors in original SQL, hash mismatch, malformed
  model IDs/references/offsets → `Rejected`.
- **All affected elements `FullyAnalyzed`/`High`:** `Ready` for Mode A.
- **Any affected scope/fragment/JOIN/parameter dependency is
  `PartiallyAnalyzed`/`Medium` (excluding hard-gate cases below):**
  Mode A may generate **only** by preserving the affected SQL verbatim when
  the parameter closure and output validation checks pass and no requested
  transformation touches it → `ReadyWithWarnings` with explicit warning(s).
  No automatic transformation.
- **Ambiguous (`Ambiguous`/`Low`) or unqualified-column signals:** preserve
  verbatim in Mode A with warning if closure passes; any transformation of
  affected scopes/fragments → `RequiresManualReview`.
- **`RequiresManualReview`/`Unsupported`/`Unknown` elements:** see construct
  table. Any `Unsupported`/`Unknown` scope or unusable table/statement
  analysis → `RequiresManualReview` (no SQL), because binding/dependency
  safety cannot be established. MERGE and unresolved DML metadata →
  `RequiresManualReview` (no SQL).
- **Requested transformation (future Mode B) on any non-fully-analyzed,
  ambiguous, non-nested/negated, or unverified fragment** →
  `RequiresManualReview` for the request; untouched candidates remain
  preserved.
- **Unsupported/unimplemented mode or optimization request** → `Rejected`
  (diagnostic naming the unsupported option).
- **Output validation failure** → result status `Failed` (Section 10), no SQL.

### Construct behavior matrix

| Construct/model signal | Mode A (preserve-all, initial) | Mode B (future explicit authorization) |
| --- | --- | --- |
| Fully analyzed scopes/predicates (`FullyAnalyzed`/`High`) | `Ready`; parameters bound per closure | Eligible only if explicitly selected and proof passes |
| Partial analysis: nested subqueries, derived tables, non-named sources, function-call SET, table-variable targets, comma/parenthesized joins | Preserved verbatim; `ReadyWithWarnings` if closure/output validation pass; otherwise `RequiresManualReview` | Not transformable → `RequiresManualReview` if selected |
| Ambiguous/unqualified column references | Preserved verbatim; `ReadyWithWarnings` if closure passes; transformations refused | `RequiresManualReview` if selected |
| `RequiresManualReview`: `Other` predicate leaves | Preserve verbatim with warning if closure passes; no rewrite | `RequiresManualReview` if selected |
| `RequiresManualReview`: MERGE | `RequiresManualReview` (no SQL) — target/actions unmodeled; do not emit unverified binding | `RequiresManualReview` |
| `Unsupported`/`Unknown` scope, statement, or analysis | `RequiresManualReview` (no SQL) | `RequiresManualReview` |
| INSERT target/columns absent from model | Preserve statement verbatim; warning; closure check required | Transform only if model later supports; else manual review |
| OUTPUT clauses not modeled | Preserve verbatim; warning; closure check | No transformation; manual review if targeted |
| Function-call SET clauses (`HasFunctionCallSetClauses`) | Preserve verbatim; partial warning | Never rewrite; manual review if selected |
| `HasUnresolvedSetClauseColumns` or unresolved DML target metadata | `RequiresManualReview` (no SQL) | `RequiresManualReview` |
| Dynamic SQL strings inside source | Opaque; preserve verbatim; warning; never rewrite inside | Never transform; manual review if targeted |
| Table-variable declarations/targets | Preserve inside dynamic batch; warning; not bound as scalar params | Never split/hoist; manual review if transformation touches scope |
| Comma joins / parenthesized join groups | Preserve verbatim; warning | No automatic JOIN changes; manual review/rejected if requested |
| `RETURN` statements | `RequiresManualReview` initially (not modeled; automatic rewrite not carried forward) | Not supported; manual review |
| Unresolved/reference-only variable requiring binding or missing parameter type metadata | `RequiresManualReview` (no SQL) | `RequiresManualReview` |
| Procedure `OUTPUT` parameters (`IsOutput` modeled) | Preserve `OUTPUT` modifier and binding | Preserve `OUTPUT` in variants |
| Execution-scope constructs (Section 8A: identity/module/error functions, temp/table/cursor objects, control flow, transactions, SET options, nested dynamic/EXEC, permissions) | Gate per Section 8A inventory: preserved-by-whole-body → `ReadyWithWarnings`; known scope-induced semantic change or unverifiable precondition → `RequiresManualReview` (no SQL); not eligible automatically | No automatic transform; per-variant scope re-validation required before any future support |
| Creation-time module SET options (`ANSI_NULLS`, `QUOTED_IDENTIFIER`) or caller-permission/ownership-chaining precondition | Missing metadata or unverified permissions → `RequiresManualReview` (no SQL); verified metadata + acknowledgement required for initial Mode A | Same precondition per generated procedure |
| Table-valued, cursor-typed, or unknown user-defined-type procedure parameters | `RequiresManualReview` initially (model lacks READONLY/table-type/`VARYING`/type-kind metadata) | Not supported until model/metadata extension |

All warnings/manual-review decisions carry structured diagnostic entries with
scope/fragment/predicate IDs where available; statuses are never silently
upgraded to success.

## 8A. Execution-Scope Semantics and Conservative Preserve-Semantics Eligibility (Feasibility Review)

Added 2026-12-20. Status: **Phase 1 implementation and hardening review
completed 2026-12-20** (this section remains the eligibility design and
verified AST inventory). This section determines whether executing a stored
procedure body through `sys.sp_executesql` preserves original SQL Server
behavior. It refines Sections 4, 5, 7, 8, 9 and 11; where a gate here conflicts
with a generic Mode A preserve-all statement, this section's fail-closed gate
wins.

### 8A.1 Feasibility conclusion

- Whole-body preservation (calling `sp_executesql` with the complete procedure
  body as one dynamic batch) is **conditionally viable** for a conservative
  subset of procedures, **not** universally semantics-preserving. Moving the
  body changes the execution scope from a named module to a separate anonymous
  batch that is compiled at execution time. Statements wholly inside the moved
  body keep their relative order and share one batch, which preserves many
  behaviors, but anything that observes the module boundary, module identity,
  creation-time settings, permissions/ownership chaining, or entry/exit state
  can differ.
- **The Analysis Model alone is not sufficient** to decide eligibility or
  parameter closure. Model parameter usages cover only analyzed query/DML
  clauses and omit several statement kinds (Section 7), and the model has no
  data for control flow, transactions, cursors, temporary tables in the main
  analysis result, global variables/functions, module SET options, or
  permissions. The generator must reparse `OriginalScript` (already required
  for source correspondence) and run a full AST **scope-sensitivity and
  closure scan** over the procedure wrapper and body. That scan is fail-closed
  verification, not a replacement analyzer: it may only narrow eligibility and
  validate closure; it must not derive or rewrite analysis semantics. No
  Analyzer/Analysis Model change is required or made here.
- Syntax validation (Section 9) remains necessary but is **not** semantic
  proof. Warnings are emitted only for constructs preserved by the whole-body
  invariant (and existing preserved partial/opaque analysis). Every **known**
  scope-induced semantic change is a `RequiresManualReview` hard gate with no
  generated SQL; warnings never mask a known semantic change.
- Recommended initial Mode A scope: complete whole-body script only, with
  (a) the full-source scope-sensitivity/closure AST scan, (b) caller-supplied
  module SET metadata (`ANSI_NULLS`, `QUOTED_IDENTIFIER`), (c) explicit
  caller-permission/ownership-chaining verification, and (d) the construct
  gates in 8A.5. Partial-body extraction remains out of scope.

### 8A.2 Execution-scope semantics of `sp_executesql`

Verified from SQL Server documentation/behavior (references in 8A.8); no SQL
was executed for this review.

- **Separate compilation batch/scope:** the `sp_executesql` statement string is
  not compiled until the `sp_executesql` call executes; it is compiled and run
  as a separate execution plan/batch with EXECUTE-like name scope and database
  context. The dynamic batch cannot reference variables declared in the calling
  batch, and local variables/cursors declared inside it are not visible to the
  calling batch. Database context changes (`USE`) last only to the end of the
  `sp_executesql` statement. Whole-body wrapping aligns the batch boundary with
  the original procedure-body boundary for statements inside the body, but not
  for module identity, creation-time settings, or permissions.
- **Variables/parameters:** the dynamic batch shares no variable scope with the
  outer procedure; values transfer only through explicit `sp_executesql`
  parameter declarations/bindings (`OUTPUT` returns scalar values on normal
  completion). Table variables declared in the body cannot be passed as
  parameters and stay inside the batch; table-valued parameters can be passed
  only as typed `READONLY` input using a user-defined table type; cursor
  variables/parameters are not ordinary scalar bindings.
- **Temporary objects:** a local temporary table (`#t`) created in a module is
  visible in all inner scopes that module invokes, but a local temporary table
  created inside a dynamic batch is dropped when that dynamic batch exits and
  is not visible to the calling batch. Moving the complete body into one batch
  keeps creation/use/drop/lifetime aligned with the original module exit;
  nested dynamic SQL that creates a temp table cannot expose it to the outer
  body in either the original or wrapped procedure. Session-scoped `##t`
  behaves like the original procedure. Partial-body extraction would break
  these rules.
- **Module identity and error context:** the dynamic batch is not the named
  procedure. `@@PROCID`/`OBJECT_NAME(@@PROCID)` no longer identify the original
  module (commonly NULL in the dynamic batch); `ERROR_PROCEDURE()` returns NULL
  for errors originating in the dynamic batch; `ERROR_LINE()` is relative to
  the dynamic batch text, not the procedure script; `@@NESTLEVEL` increases
  (docs: `sp_executesql` returns `2 + current nesting level`). Error
  number/severity/state/message inside a same-batch `TRY...CATCH` are
  preserved.
- **Entry/exit state:** `@@ROWCOUNT` and `@@ERROR` are reset per statement and
  a same-batch sequence is preserved; however, entry values differ because the
  generated wrapper executes declarations/assignments before the dynamic batch,
  and non-aborting inner errors do not leave the caller's `@@ERROR` set
  (`sp_executesql` returns its own success/failure code). `RETURN <value>` is
  not allowed inside dynamic SQL (Msg 178: a RETURN statement with a return
  value cannot be used in this context); bare `RETURN` exits only the dynamic
  batch, and the inner return value is not propagated as the module return
  code.
- **Permissions/ownership chaining:** a dynamic-SQL batch is not owned by the
  procedure owner; ownership chaining does not apply to objects referenced in
  dynamic SQL, so permission checks fall back to the current execution context
  (which `sp_executesql` itself does not change). A procedure that works for a
  caller holding only `EXECUTE` on the procedure can fail after conversion
  unless the caller has the required object permissions or another permission
  mechanism (for example signing/certificate deployment configuration) is in
  place. Caller permissions/catalog ownership are not statically knowable from
  the script/model.
- **SET options:** stored procedures capture `SET ANSI_NULLS` and
  `SET QUOTED_IDENTIFIER` at creation time and use those captured settings;
  other SET options run with execute-time/session settings. SET statements run
  inside a procedure or dynamic batch are restored when that procedure/batch
  returns. For a nested batch using `sp_executesql`/`EXEC()`, parsing begins
  with the session `QUOTED_IDENTIFIER` setting, or with the containing stored
  procedure's setting when nested inside a procedure; a
  `SET QUOTED_IDENTIFIER` inside the nested batch changes parsing from that
  point while leaving the session setting unchanged. Thus generated procedures
  must be created with the original module's captured settings, and
  `SET ANSI_NULLS`/`SET QUOTED_IDENTIFIER` statements inside the body cannot be
  assumed to behave as they did in static procedure code.
- **Compilation/object resolution:** the dynamic batch is compiled as a unit at
  execution time; compile-time/schema/object-resolution errors and deferred
  name resolution can surface differently than in a procedure, and a
  same-batch compile error is not catchable by a same-batch `TRY...CATCH`.
  Schema state and compile behavior are not statically verifiable.

### 8A.3 Scope-sensitive construct inventory and detection capabilities

Legend for detection columns: **Reliable** = source AST node/property
unambiguously identifies the construct (verified against installed ScriptDom
`180.154.0`, T-SQL 160 parser); **Partial** = detectable with additional
context/classification and completeness caveats; **Unsupported** = not
representable/verifiable from the current model/source alone. "Model" is the
existing `SqlJoinUsageAnalysisResult`/`Analysis` contract; "AST" is the
proposed generator-side full-source scan. Gate outcomes are defined in 8A.5.

#### 8A.3.1 Identity, scope, session and error functions

| Construct | Whole-body effect | AST detection (verified node) | Model today | Gate / action | Model gap |
| --- | --- | --- | --- | --- | --- |
| `SCOPE_IDENTITY()` | Preserved for whole-body: insert and read stay in the same dynamic-batch scope; unsafe only if body is split (out of scope) | Reliable: `FunctionCall` + `FunctionName` Identifier | Unsupported | `ReadyWithWarnings` (whole-body invariant) | No function/scope-construct metadata |
| `IDENT_CURRENT()` | Preserved: table-global, not scope/session dependent | Reliable: `FunctionCall` | Unsupported | `Ready` | Same |
| `@@IDENTITY` | Preserved: session-wide; original trigger/deprecation sensitivity unchanged | Reliable: `GlobalVariableExpression` (`Name` includes `@@`) | Unsupported | `ReadyWithWarnings` | Same |
| `@@ROWCOUNT` | Statement sequence preserved inside batch; entry-reaching read differs because wrapper executes before batch | Reliable: `GlobalVariableExpression` | Unsupported | Entry-reaching occurrence → `RequiresManualReview`; otherwise `ReadyWithWarnings` | Same |
| `@@ERROR` | Statement-adjacent use preserved inside batch; entry-reaching read differs; non-aborting inner errors do not set caller `@@ERROR` | Reliable: `GlobalVariableExpression` | Unsupported | Entry-reaching occurrence → `RequiresManualReview`; otherwise `ReadyWithWarnings`; caller boundary documented limitation | Same |
| `@@PROCID` | Module identity changes: dynamic batch is not the named procedure (commonly NULL) | Reliable: `GlobalVariableExpression` | Unsupported | `RequiresManualReview` | Same |
| `@@NESTLEVEL` | Value increases via `sp_executesql` (2 + current nesting level); nested calls/dynamic increase further | Reliable: `GlobalVariableExpression` | Unsupported | `RequiresManualReview` | Same |
| `ERROR_PROCEDURE()` | Null/different for errors originating in dynamic batch; nested-callee-origin cases cannot be reliably classified | Reliable: `FunctionCall` | Unsupported | `RequiresManualReview` | Same |
| `ERROR_LINE()` | Relative to dynamic batch text, not procedure script line numbers | Reliable: `FunctionCall` | Unsupported | `RequiresManualReview` | Same |
| `ERROR_MESSAGE()`, `ERROR_NUMBER()`, `ERROR_SEVERITY()`, `ERROR_STATE()` | Preserved when caught in same-batch `TRY...CATCH` | Reliable: `FunctionCall` | Unsupported | `ReadyWithWarnings` | Same |
| `@@TRANCOUNT`, `XACT_STATE()` | Session transaction state preserved inside whole body; error/rollback boundary residual limitation | Reliable: `GlobalVariableExpression` / `FunctionCall` | Unsupported | `ReadyWithWarnings` | Same |
| `@@FETCH_STATUS`, `CURSOR_STATUS()` | Preserved for cursors created/used wholly inside body (same batch) | Reliable: `GlobalVariableExpression` / `FunctionCall` | Unsupported | `ReadyWithWarnings` | Same |
| `@@OPTIONS`, `CONTEXT_INFO()`, `SESSION_CONTEXT()`, `@@SPID`, `ORIGINAL_LOGIN()`, `SYSTEM_USER`, `SUSER_SNAME()`, `USER_NAME()`, `HAS_PERMS_BY_NAME()` | Session/context values preserved when creation-time SET metadata and permissions are verified; security context unchanged by `sp_executesql` | Reliable: `GlobalVariableExpression` / `FunctionCall` / `ParameterlessCall` (verified for `ORIGINAL_LOGIN`, `SYSTEM_USER`) | Unsupported | `ReadyWithWarnings` subject to module SET and permission gates | Same |

#### 8A.3.2 Variables, parameters and type transfer

| Construct | Whole-body effect / transfer rule | AST detection | Model today | Gate / action | Model gap |
| --- | --- | --- | --- | --- | --- |
| Scalar procedure parameters (built-in types, plus system alias `sysname`) | Declare/bind in `sp_executesql` with preserved name spelling/type/length/MAX/precision/scale/`OUTPUT`; values and assignments preserved; defaults stay in outer header | Reliable: `ProcedureParameter` (`VariableName`, `DataType`, `Modifier`, `Nullable`, `Value`); scalar vs `UserDataTypeReference` | Partial: names/types/`IsOutput`/defaults present; no declaration offsets; usages clause-limited | `Ready` after full AST closure and declaration-snippet parse validation | Complete variable-reference inventory; declaration offsets; user-defined type kind |
| Scalar `OUTPUT` parameters | `@p <type> OUTPUT` definition and `@p = @p OUTPUT` binding preserve values on normal completion; TVP cannot be `OUTPUT`; abort-path output state residual limitation | Reliable: `ProcedureParameter.Modifier = Output` | Partial (`IsOutput` modeled) | `Ready` when scalar binding valid | Same |
| User-defined alias/CLR/unknown type parameters | Type text alone cannot distinguish alias type from table type; emit only validated structured metadata | Partial: `UserDataTypeReference`; table-type nature needs catalog metadata | Partial (text only) | `RequiresManualReview` initially unless caller metadata/type kind supplied | Type-kind metadata and safe type validation |
| Table-valued parameter (TVP, `READONLY` table type) | Can be passed to `sp_executesql` only as typed `READONLY` input (no `OUTPUT`); model drops `READONLY`/table-type kind; must not guess | Reliable in source AST: `ProcedureParameter.Modifier = ReadOnly`, `DataType = UserDataTypeReference`; classification as table type still Partial | Partial/Unsupported (`IsOutput=false`, type text only, no `READONLY`/table-type flag) | `RequiresManualReview` initially | Preserve `Modifier`/READONLY/table-type metadata |
| Cursor-typed procedure parameter (`cursor [VARYING] OUTPUT`) | Not a normal scalar binding; requires `ISVARYING`/`OUTPUT`/cursor-placeholder handling; model lacks `IsVarying` | Reliable node: `ProcedureParameter` with `DataType = SqlDataTypeReference` name `cursor`, `Modifier = Output`, `IsVarying` | Partial/Unsupported (cursor text, `IsOutput`, no `IsVarying`/cursor flag) | `RequiresManualReview` | Cursor parameter metadata |
| Local scalar variables | Declared/used wholly inside body stay inside dynamic batch; do not bind as parameters; no hoisting | Reliable: `VariableReference` in all expressions; declarations `DeclareVariableElement`/`VariableReference` (verified through usage nodes) | Partial: declarations/usages only in analyzed clauses; no declaration offsets | Closure scan: every referenced variable must be bound param or declared in body; else `RequiresManualReview`/`Rejected`; otherwise `Ready` | Full usage inventory; declaration offsets |
| Table variables | `DECLARE @t TABLE` cannot be a `sp_executesql` parameter; stays inside batch; schema not modeled | Reliable nodes: `DeclareTableVariableStatement`/`DeclareTableVariableBody`, `VariableTableReference` | Partial (declaration/target/source in modeled clauses; schema absent) | `ReadyWithWarnings` when wholly inside whole body | Table schema; full references |
| Local cursor variables and cursor declarations | Cursor variables/declarations created/used inside body stay in the same batch; not scalar-bound; local cursor visibility preserved | Reliable nodes: `DeclareVariableElement` (DataType text `cursor`), `SetVariableStatement.Variable`, `DeclareCursorStatement`/`CursorDefinition`, `OpenCursorStatement`/`CursorId`, `FetchCursorStatement`, `CloseCursorStatement`, `DeallocateCursorStatement` | Partial (`LocalVariable` with DataType text `cursor`; no cursor-specific flag; cursor operations unmodeled) | `ReadyWithWarnings` when wholly inside whole body; cursor parameter/outer reference → `RequiresManualReview` | Cursor metadata/operations |
| Reference-only/undeclared variables | No declaration/type; cannot emit binding/declaration; outer-batch variables are inaccessible inside dynamic SQL and batch variables are invisible outside | Reliable: unresolved `VariableReference`/`Parameter` name after declaration scan | Partial (`ReferenceOnly`, `IsDeclared == false`) | `RequiresManualReview` (no SQL) if referenced inside body and not declared there | Complete declarations |

#### 8A.3.3 Temporary objects, control flow, security and SET context

| Construct | Whole-body effect | AST detection | Model today | Gate / action | Model gap |
| --- | --- | --- | --- | --- | --- |
| Local temp table `#t` (`CREATE TABLE`, `SELECT ... INTO`, `DROP TABLE`, `TRUNCATE TABLE`, `INSERT`/`SELECT`/`UPDATE`/`DELETE` references) | Wholly inside body: visible to nested scopes, dropped at batch exit matching original module exit; nested dynamic-created temp tables remain invisible to outer body in both forms | Partial/Reliable: `CreateTableStatement` (`SchemaObjectName` identifier starts `#`), `SelectStatement.Into`, `DropTableStatement`, `TruncateTableStatement`, table references; name-based classification is Partial | Unsupported in main result (separate `Analysis/TemporaryTables` helper is not part of the generation contract) | `ReadyWithWarnings` when wholly inside whole body; partial-body/out-of-body use → `RequiresManualReview` | Main-model temp-table inventory |
| Global temp table `##t` | Session-scoped; persists after batch like original procedure | Partial/Reliable: `CreateTableStatement` identifier starts `##` and table references | Unsupported | `ReadyWithWarnings` | Same |
| `IF`/`WHILE`/`BEGIN...END`/`CONTINUE`/`BREAK`/`PRINT`/`WAITFOR` | Relative control flow preserved inside one batch | Reliable: `IfStatement`, `WhileStatement`, `ContinueStatement`, `BreakStatement`, `PrintStatement`, `WaitForStatement` (`WaitForOption`) | Unsupported | `Ready` (ordinary preserved statements) | Statement inventory |
| `GOTO`/labels | Batch-scoped; preserved when both labels and jumps are inside whole body; no cross-boundary labels possible in complete body | Reliable: `GoToStatement` (`LabelName`), `LabelStatement` (`Value` includes trailing colon) | Unsupported | `ReadyWithWarnings` (whole-body invariant) | Statement inventory |
| `TRY...CATCH`, `THROW`, `RAISERROR` | Wholly inside body: catch/control flow preserved; error identity functions separately gated; escaping-error/compile-error boundary residual limitation | Reliable: `TryCatchStatement`, `ThrowStatement` (`ErrorNumber`/`Message`/`State`, bare THROW nulls), `RaiseErrorStatement` | Unsupported | `ReadyWithWarnings`; `ERROR_PROCEDURE`/`ERROR_LINE` usages → `RequiresManualReview` | Statement inventory/error metadata |
| `RETURN` | `RETURN <value>` is illegal inside `sp_executesql` (Msg 178); bare `RETURN` exits only the batch; module return code not propagated | Reliable: `ReturnStatement` | Unsupported | `RequiresManualReview` (existing decision #10; no automatic rewrite) | RETURN modeling/lowering future |
| Transactions (`BEGIN`/`SAVE`/`COMMIT`/`ROLLBACK`, `@@TRANCOUNT`, `XACT_STATE()`) | Session transaction preserved inside body; error/rollback boundary residual limitation | Reliable: `BeginTransactionStatement`, `SaveTransactionStatement`, `CommitTransactionStatement`, `RollbackTransactionStatement` | Unsupported | `ReadyWithWarnings` | Statement inventory |
| `EXECUTE AS`/`REVERT` in body; procedure header `WITH EXECUTE AS` | Body context switches interact with dynamic-batch scope/stack; header option preserved verbatim; dynamic-SQL permission/context behavior differs | Reliable: `ExecuteAsStatement` (`ExecuteContext.Kind`), `RevertStatement`; header `ExecuteAsProcedureOption`/`ExecuteAsClause` | Unsupported for body statements; header not modeled | Body `EXECUTE AS`/`REVERT` → `RequiresManualReview`; header preserved subject to permission gate | Security-context metadata |
| `EXEC proc`/`INSERT EXEC`/nested `sp_executesql`/`EXEC(@sql)` | Preserved verbatim; adds a nesting level, loses ownership chaining for dynamic SQL, callee `@@NESTLEVEL` changes, and dynamic/EXEC string content is opaque | Reliable outer nodes: `ExecuteStatement` (`Options`) → `ExecuteSpecification` (`Variable`, `LinkedServer`, `ExecuteContext`, `ExecutableEntity`), `ExecutableProcedureReference`/`ProcedureReferenceName`/`ExecuteParameter`, `ExecutableStringList`; content inside string literal Partial/Unsupported | Unsupported | `ReadyWithWarnings` (opaque/nesting warning) plus permission precondition; nested dynamic text never rewritten/analyzed inside | Nested EXEC/dynamic inventory |
| `USE` database context | Changes last only to end of `sp_executesql` statement, matching procedure exit for whole-body; cross-database permission gate still applies | Reliable: `UseStatement` | Unsupported | `ReadyWithWarnings` subject to permission precondition | Statement inventory |
| Runtime `SET` options (`NOCOUNT`, `XACT_ABORT`, `ROWCOUNT`, `LANGUAGE`, `DATEFORMAT`, `TRANSACTION ISOLATION LEVEL`, `IDENTITY_INSERT`, `CONTEXT_INFO`, `STATISTICS`, `TEXTSIZE`, etc.) | Restored after dynamic batch just as after stored procedure exit; preserved within whole body; error/transaction boundary residual limitation | Reliable verified nodes: `PredicateSetStatement` (`Options` flags + `IsOn`), `SetRowCountStatement`, `SetCommandStatement`/`GeneralSetCommand`, `SetTransactionIsolationLevelStatement`, `SetIdentityInsertStatement`, `SetStatisticsStatement`, `SetTextSizeStatement` | Unsupported | `ReadyWithWarnings` | Statement inventory |
| `SET QUOTED_IDENTIFIER`/`SET ANSI_NULLS` inside body | Static procedure body ignores/uses creation-time setting, while nested dynamic batch parses/applies `SET QUOTED_IDENTIFIER`/`ANSI_NULLS` from that point; semantic difference | Reliable: `PredicateSetStatement` flags `QuotedIdentifier`, `AnsiNulls` | Unsupported | `RequiresManualReview` | Module SET-option metadata |
| Batch-control/parse SET options (`PARSEONLY`, `NOEXEC`, `FMTONLY`, `SHOWPLAN_XML`, related special options) | Batch compilation/parse-control effects differ or are restricted to batch-only usage | Reliable: `PredicateSetStatement` flags (`ParseOnly`, `NoExec`, `FmtOnly`, `ShowPlanXml`) | Unsupported | `RequiresManualReview` | Statement inventory |
| Creation-time module settings (`ANSI_NULLS`, `QUOTED_IDENTIFIER`) | Captured when procedure is created; dynamic batch inside a procedure parses with the procedure's setting, but generated script deployment/catalog metadata is not represented in script/model | Unsupported from script/model alone (requires catalog metadata) | Unsupported | Missing/mismatched metadata → `RequiresManualReview`; both ON with deterministic deployment preamble/validation → pass | Request metadata addition (Section 4) |
| Ownership chaining / caller permissions | Dynamic-SQL batch has no owner, so chaining does not apply; permissions checked against current execution context; statically unknowable | Unsupported (depends on database principals, object owners, signing/certificates, callers) | Unsupported | `RequiresManualReview` unless caller/deployment explicitly verifies caller permissions (`CallerPermissionsVerified`); not a warning | Request/deployment precondition, not analyzer |
| Non-temp DDL/administrative statements (non-temp `CREATE`/`ALTER`/`DROP`/`TRUNCATE`, `DBCC`, backup/restore, `CHECKPOINT`, `RECONFIGURE`, `KILL`, `BULK INSERT`, etc.) | Compilation, transaction, permission and scope effects not modeled; outside conservative initial boundary | Partial/Reliable for verified nodes (`CreateTableStatement` non-`#`, `DropTableStatement`, `TruncateTableStatement`, `DbccStatement`, `BackupDatabaseStatement`, `CheckpointStatement`, `ReconfigureStatement`, `KillStatement`, `BulkInsertStatement`); other DDL Partial | Unsupported | `RequiresManualReview` initially | Statement/DDL inventory |
| Dynamic SQL string content/construction (including nested `EXEC` string) | Opaque; preserved verbatim; outer variable references in construction/bindings are visible to AST scan, inner text is not; `@@NESTLEVEL`/error/permission effects inside nested dynamic cannot be scanned | Partial for outer `VariableReference`s in string expressions/bindings; Unsupported for content inside string literal | Unsupported (documented opaque) | `ReadyWithWarnings` (opacity warning) plus permission precondition; never rewrite inside; closure requires binding outer params used in construction/bindings | None planned; static limits |
| Schema/compile-time behavior, caller-visible exit state and metadata/performance | Early compile errors, object resolution, caller `@@ERROR`/`RETURN`/metadata (`sys.sql_expression_dependencies` does not track dynamic SQL), line numbers, plan cache/parameter sniffing cannot be proven preserved | Unsupported | Unsupported | Residual limitations (8A.6); not statically gateable per statement | Documented limitation |
| Existing modeled constructs (`MERGE`, `OUTPUT`, INSERT target/columns, function-call SET, table-variable DML, comma joins, dynamic SQL strings, `RETURN`, unresolved variables) | Existing Section 8/11 behavior remains in force; Section 8A gates are additive | Per Section 8/11 | Per Section 8/11 | Existing gates unchanged | Existing contract gaps |

### 8A.4 Detection capabilities and required generator-side scan

- **Source reparse and wrapper validation:** parse `OriginalScript` once with
  `TSql160Parser(initialQuotedIdentifiers: true)` (fixed parser baseline).
  Accept a single procedure wrapper of type `CreateProcedureStatement`,
  `CreateOrAlterProcedureStatement`, or `AlterProcedureStatement` (all three
  verified; `CREATE OR ALTER` and `ALTER` are distinct node types). Validate
  that the supplied body span is the **complete** `StatementList` of the
  wrapper (statement offsets/lengths) with no unparsed/missing statements and
  no executable statements outside the dynamic body; partial-body requests are
  `RequiresManualReview`/`Rejected` for initial Mode A.
- **Full AST walk (not clause-only):** walk every node in the parsed wrapper
  and body using the verified node types in 8A.3; detect all
  `GlobalVariableExpression`/scope functions, control-flow/error/transaction/
  cursor/SET/temp/security/DDL constructs, procedure options, and parameter
  modifiers. This is required because current model collection only covers
  analyzed query/DML clauses and `AnalyzeQuery` returns early when a query has
  no `FROM` clause.
- **Full variable/parameter closure:** collect every declared procedure
  parameter (from the wrapper AST and model, cross-checked) and every local
  variable/table-variable/cursor declaration in the body; collect every
  `VariableReference` occurrence anywhere in the body (including
  `SetVariableStatement.Variable`, `IF`/`WHILE` conditions, `INSERT ... VALUES`,
  `EXEC` arguments, `PRINT`, `RAISERROR`/`THROW`, `WAITFOR`, `RETURN`,
  `FETCH ... INTO`, cursor operations, and nested dynamic-SQL
  construction/bindings). Every referenced scalar name must be either a
  planned/bound procedure parameter or declared inside the dynamic batch;
  unresolved/reference-only names, conflicts, and duplicate declarations fail
  closed. Generated wrapper variable names (`@__GDS_...`) are checked against
  all names found by the scan, not only model names.
- **Parameter metadata cross-check:** inspect `ProcedureParameter.DataType`,
  `Modifier`, `IsVarying`, and `Nullable`/`Value` from the wrapper AST and
  compare with model metadata. Built-in scalar type declarations are emitted
  and re-parsed as a declaration snippet before use; `READONLY`/user-defined
  type/cursor classification gaps fail closed per 8A.3.2/8A.5.
- **Inner SQL revalidation:** after assembly, extract and reparse the dynamic
  SQL literal (Section 9) and verify the same closure/whole-body preservation
  invariants. Mode A preserves body text byte-for-byte, so the inner parse is
  an invariant check; any mismatch is `Failed`/no SQL.
- **What the scan does not do:** it does not execute SQL, inspect database
  metadata/permissions, resolve schema/object existence, parse or rewrite
  dynamic SQL string contents, or derive join/predicate/schema semantics. It
  only identifies source constructs and validates safety/closure invariants;
  metadata gaps remain documented gaps for future analyzer/model work.

### 8A.5 Conservative eligibility rules and decision table

**Evaluation order (fail closed):** `Rejected` (invalid input/model/source/
options, malformed metadata, body-span mismatch/parse errors) → any
`RequiresManualReview` hard gate → `ReadyWithWarnings` (all gates pass, with
scope-sensitive preserved construct or existing preserved partial/opaque
warning) → `Ready` (all gates pass, no warnings). A single hard-gate
`RequiresManualReview` or `Rejected` produces no `GeneratedSql` and cannot be
overridden by options.

**Hard gates (initial Mode A; `RequiresManualReview`, no SQL, unless
`Rejected`):**

1. Incomplete/ambiguous body span, partial-body request, or explicit statement
   outside the body that would observe/mutate the body scope.
2. Any `RETURN` statement in the body (existing decision #10; no automatic
   rewrite; `RETURN <value>` additionally cannot execute in `sp_executesql`).
3. `@@PROCID`, `@@NESTLEVEL`, `ERROR_PROCEDURE()`, or `ERROR_LINE()` present
   anywhere in the body (including nested expressions).
4. `@@ROWCOUNT` or `@@ERROR` whose value can be observed at body entry before
   a preceding body statement executes (conservatively: in the first
   top-level statement/entry-reaching control-flow condition).
5. `SET QUOTED_IDENTIFIER` or `SET ANSI_NULLS` inside the body; batch-control
   SET options (`PARSEONLY`, `NOEXEC`, `FMTONLY`, `SHOWPLAN_XML`, and related
   parse/compile-control flags).
6. `EXECUTE AS`/`REVERT` statements inside the body; any procedure parameter
   that is a table-valued parameter, cursor type, or non-system user-defined
   type not proven scalar; any unresolved/reference-only variable needed in
   the body; any cursor/table variable parameter attempt.
7. Non-temp DDL/administrative statements (table 8A.3.3), `MERGE`, unresolved
   SET-clause targets, `Unsupported`/`Unknown` model elements, and any
   unlisted/unknown construct (fail closed by default).
8. Missing or mismatched creation-time `ANSI_NULLS`/`QUOTED_IDENTIFIER`
   metadata (initial requirement: caller-supplied metadata with both ON and a
   deterministic validated way for the generated script to establish those
   settings when deployed; exact preamble/script mechanism approval-required).
   `QuotedIdentifierOn = false` or `AnsiNullsOn = false` is out of initial
   scope (fixed parser assumes quoted identifiers ON; `ANSI_NULLS OFF` is
   deprecated and comparison semantics differ).
9. `CallerPermissionsVerified` is `false`/absent when the body references
   schema objects or executes procedures (permission/ownership-chaining
   precondition not acknowledged). This is a verified deployment precondition,
   not an analyzer finding; when explicitly acknowledged it passes with a
   recorded warning/diagnostic rather than being silently ignored.
10. Existing partial/opaque gates from Section 8 that require manual review
    remain in force.

**Warnings (`ReadyWithWarnings`, executable SQL emitted only if all hard gates
pass):** scope-sensitive constructs preserved by the whole-body invariant
(8A.3: `SCOPE_IDENTITY`, `@@IDENTITY`, statement-adjacent `@@ROWCOUNT`/
`@@ERROR`, `ERROR_MESSAGE`/`NUMBER`/`SEVERITY`/`STATE`, transaction state,
`@@FETCH_STATUS`/cursor variables wholly inside body, temp/table variables,
`GOTO`/labels, `TRY...CATCH`/`THROW`/`RAISERROR`, `WAITFOR`/ordinary control
flow warnings where applicable, nested `EXEC`/dynamic opacity, `USE`,
preserved runtime SET options, session/context functions), plus existing
preserved partial/ambiguous analysis warnings. Each warning carries a stable
diagnostic code and construct name and states that it is valid only under the
whole-body invariant. Warning diagnostics do **not** represent accepted
semantic changes; any known semantic change is in the hard-gate list above.

**Decision table (examples assume valid request/model/parse and Section 8A
whole-body span; all "with metadata/permissions verified" means
`ANSI_NULLS=ON`, `QUOTED_IDENTIFIER=ON`, and
`CallerPermissionsVerified=true`):**

| Example procedure body (abridged) | Outcome | Reason |
| --- | --- | --- |
| `@id int`; `UPDATE dbo.T SET c = @id WHERE id = @id; SELECT * FROM dbo.T WHERE id = @id;` with metadata/permissions verified | `Ready` | Ordinary analyzed SQL preserved verbatim; scalar param closure passes |
| Same as above, but caller did not verify permissions | `RequiresManualReview` | Ownership chaining lost for dynamic SQL; caller permission precondition unverified |
| Same as above, but `AnsiNullsOn`/`QuotedIdentifierOn` metadata unknown | `RequiresManualReview` | Creation-time module SET settings cannot be established |
| `CREATE TABLE #t (...); INSERT #t ...; SELECT ... FROM #t; DROP TABLE #t;` | `ReadyWithWarnings` | Temp table wholly inside batch; lifetime aligns with procedure exit |
| `INSERT dbo.T ...; SELECT SCOPE_IDENTITY();` | `ReadyWithWarnings` | Same dynamic-batch scope preserves identity read |
| `DECLARE @x int = @@ROWCOUNT; ...` (first statement reads entry rowcount) | `RequiresManualReview` | Wrapper statements before batch change entry `@@ROWCOUNT` |
| `UPDATE dbo.T ...; SET @n = @@ROWCOUNT;` | `ReadyWithWarnings` | Statement-adjacent rowcount sequence preserved inside batch |
| `IF @@ERROR <> 0 ...` as first body statement | `RequiresManualReview` | Entry error state differs after wrapper |
| `BEGIN TRY ... END TRY BEGIN CATCH SELECT ERROR_MESSAGE(), ERROR_NUMBER(); END CATCH` | `ReadyWithWarnings` | Same-batch CATCH preserves error message/number/severity/state |
| Same CATCH using `ERROR_PROCEDURE()` or `ERROR_LINE()` | `RequiresManualReview` | Module name/line number relative to procedure changes in dynamic batch |
| `SELECT OBJECT_NAME(@@PROCID);` or `SELECT @@NESTLEVEL;` | `RequiresManualReview` | Module identity/nesting level changes |
| `IF @x = 0 RETURN 5;` or bare `RETURN;` | `RequiresManualReview` | Existing RETURN policy; value form is illegal in dynamic SQL and return code not propagated |
| `@t dbo.MyTableType READONLY` parameter; `@c cursor OUTPUT` parameter | `RequiresManualReview` | Model lacks READONLY/table-type/`VARYING` metadata; cannot guess binding |
| `DECLARE @c CURSOR; ... OPEN/FETCH/CLOSE/DEALLOCATE ...` wholly inside body | `ReadyWithWarnings` | Local cursor sequence stays in same batch; not a scalar parameter |
| `EXECUTE AS USER = 'guest'; ...; REVERT;` inside body | `RequiresManualReview` | Security-context stack/scope across batch boundary |
| `SET NOCOUNT ON; UPDATE ...;` with metadata/permissions verified | `ReadyWithWarnings` | Runtime SET option restored at batch exit matching procedure exit |
| `SET QUOTED_IDENTIFIER OFF; SELECT "x";` inside body | `RequiresManualReview` | Parse-time setting behaves differently in nested dynamic batch vs static procedure |
| `EXEC dbo.Q @p;` with metadata/permissions verified | `ReadyWithWarnings` | Nested call preserved verbatim; permission/nesting caveat recorded |
| `SET @sql = N'SELECT @p'; EXEC sp_executesql @sql, N'@p int', @p = @p;` with metadata/permissions verified | `ReadyWithWarnings` | Nested dynamic SQL opaque, outer `@p` closure found by AST scan |
| `MERGE dbo.T ...` | `RequiresManualReview` | Existing unmodeled MERGE gate |
| Invalid SQL / body span mismatch / malformed parameter metadata | `Rejected` | Input/source/model/contract validity failure |

### 8A.6 Initial boundaries, unsupported constructs and residual limitations

- **Initial Mode A boundaries:** complete stored procedure scripts only; single
  procedure wrapper; whole-body preservation; no partial-body/fragment
  preservation mode; no RETURN lowering or rewrite; no TVP/cursor/user-defined
  type parameter support until model/metadata exists; no setting inference from
  script; no automatic permission/ownership-chaining verification; no schema or
  database metadata inspection; no dynamic-SQL string analysis/rewriting; no
  claim of plan/performance preservation.
- **Unsupported/unknown constructs:** all items in 8A.3 marked
  `RequiresManualReview` or `Unsupported` gate are unsupported initially; any
  construct not in the verified inventory is also `RequiresManualReview`
  (fail-closed default, not warning). Existing Section 11 unsupported
  constructs/limitations remain in force.
- **Residual limitations not statically provable:** object/schema resolution and
  compile-time errors; schema binding/computed columns/filtered indexes and
  other database-option-dependent behavior; collation/case sensitivity;
  permission/catalog/signing configuration beyond the explicit acknowledgement;
  caller-visible `@@ERROR`/`@@ROWCOUNT`/return-code state after the procedure
  returns; error metadata/line numbers/procedure names observed by callers or
  extended events; `sys.sql_expression_dependencies` not tracking dynamic SQL;
  data-dependent behavior, triggers/functions invoked at runtime, cross-
  database/linked-server behavior; plan caching/parameter sniffing and
  performance; abort-path OUTPUT parameter state; SQL Server version-specific
  behavior. These are documented risks, not proven preserved.
- **Future model/analyzer work (separate task, not this review):** full
  variable-reference/declaration inventory (all statement kinds), parameter
  `READONLY`/table-type/`IsVarying`/declaration offsets, statement/control-flow/
  transaction/cursor/SET/temp-table inventory (or integration of temporary-table
  analysis), and explicit procedure module SET metadata. Until then the
  generator's fail-closed AST scan owns eligibility/closure and blocks
  unsupported metadata.

### 8A.7 Parameter/variable transfer assumptions validated

| # | Assumption | Verdict | Consequence for generator |
| --- | --- | --- | --- |
| 1 | Procedure parameters can be transferred by declaring/binding them in `sp_executesql` with preserved name/type/OUTPUT | **Conditionally valid** for built-in scalar types and `sysname`; unknown/user-defined types cannot be safely classified from text; declared snippet must be re-parsed | Bind scalar params exactly; block unproven types |
| 2 | Procedure `OUTPUT` parameter changes propagate back to the caller | **Valid for normal completion** via `@p = @p OUTPUT`; TVP cannot be OUTPUT; abort-path output state is a residual limitation | Preserve `OUTPUT` in definition and binding; never mark TVP OUTPUT |
| 3 | Analysis Model parameter usages are complete enough for closure | **Invalid/incomplete:** model collects usages only in analyzed query/DML clauses; misses SET, IF/WHILE, INSERT VALUES, EXEC args, PRINT, RAISERROR/THROW, WAITFOR, RETURN, FETCH, cursor ops, nested dynamic construction/bindings, `SELECT @p` without FROM | Full-body AST variable scan is mandatory; model alone cannot prove closure |
| 4 | Local variables/table variables declared inside body remain in scope inside the dynamic batch without binding | **Valid** when the complete body is preserved and declarations/usages are wholly inside it; partial-body extraction breaks scope | Whole-body invariant; closure scan enforces declarations; never hoist/bind locals |
| 5 | Table-valued/table-variable transfer works like scalar parameters | **Invalid as stated:** table variables cannot be passed to `sp_executesql`; TVPs can be passed only as typed `READONLY` input with a user-defined table type, and model loses READONLY/table-type metadata | Keep table variables in batch; block TVP/user-type parameters until metadata support |
| 6 | Cursor variables/parameters can be kept or transferred safely like scalars | **Partially true/invalid for parameters:** local cursor variables/declarations kept inside batch are preserved; procedure cursor parameters need `VARYING`/OUTPUT/cursor-placeholder handling absent from model | Allow local cursors with warning; block cursor-typed params |
| 7 | Outer-batch variables can be referenced inside dynamic SQL, or inner variables are visible outside | **Invalid:** `sp_executesql` cannot reference variables declared in the calling batch, and local variables/cursors in the batch are not visible outside; database context changes end at statement end | Only bind parameters; unresolved references fail closed; suffix/client cannot observe batch locals |
| 8 | Nested dynamic SQL/EXEC can remain verbatim and opaque without affecting safety | **Valid for preservation and closure only:** nested text/bindings stay verbatim; outer params used in construction/bindings must bind; inner content cannot be scanned, adds nesting/permission effects, and cannot be rewritten | Preserve verbatim with opacity warning + permission precondition; never analyze/rewrite inside strings |

### 8A.8 Sources consulted for scope semantics

- Microsoft Learn: `sp_executesql (Transact-SQL)`; `SET Statements
  (Transact-SQL)`; `SET QUOTED_IDENTIFIER (Transact-SQL)`; `SET ANSI_NULLS
  (Transact-SQL)`; `CREATE PROCEDURE (Transact-SQL)`; `CREATE TABLE
  (Transact-SQL)`; `@@NESTLEVEL`; `@@ROWCOUNT`; `@@ERROR`; `ERROR_PROCEDURE`;
  `ERROR_LINE`; `SCOPE_IDENTITY`; `THROW`; `EXECUTE AS`; `RETURN`.
- Erland Sommarskog, "The Curse and Blessings of Dynamic SQL"
  (`https://sommarskog.se/dynamic_sql.html`) — dynamic-SQL variable scope,
  temp-table lifetime, ownership chaining/permissions, `RETURN` behavior.
- ScriptDom AST verification: external temporary harness using installed
  `Microsoft.SqlServer.TransactSql.ScriptDom` `180.154.0`,
  `TSql160Parser(initialQuotedIdentifiers: true)`, parsing representative
  snippets and reflecting node types/properties; no database/SQL execution.
  (Harness was outside the repository and was removed after the review.)

## 9. SQL Assembly and Validation

### Assembly strategy

- The structure plan is immutable and ordered; assembly uses `StringBuilder`
  with precomputed validated slices and a deterministic layout (stable line
  endings within generated text; preserved spans retain original bytes).
- **Mode A layout (implemented, hardened):**
  1. Original header slice `OriginalScript[0..BodyStartOffset)`.
  2. `DECLARE @__GDS_Sql NVARCHAR(MAX);` and, when procedure parameters are
     transferred, a collision-free second declaration
     `DECLARE @__GDS_Params NVARCHAR(MAX);`.
  3. Assignment of the preserved original body as a max-typed escaped
     national literal expression: `CAST(N'...' AS NVARCHAR(MAX))` followed by
     `+ N'...'` chunks when chunking is required.
  4. When parameters are transferred: assignment of the parameter-definitions
     text to the second variable using the same max-typed literal expression.
     A second variable is required because `EXECUTE` arguments cannot be cast
     expressions.
  5. `EXEC sys.sp_executesql @__GDS_Sql[, @__GDS_Params, <parameter bindings>];`
     (no definitions/binding arguments when no procedure parameters are
     referenced).
  6. Original suffix slice.
- Parameter definitions/bindings are emitted from the validated parameter
  plan; order is deterministic (e.g., source/parameter declaration order from
  the analysis result), with names/types/OUTPUT preserved.
- No text is generated for fragments/predicates in Mode A beyond the original
  body; future Mode B edits use the same validated-replacement mechanism.
- Statement separators, line endings, and original comments/trailing text are
  never normalized in preserved spans.

### Validation steps after assembly

Reparse the complete generated script using `TSql160Parser(
initialQuotedIdentifiers: true)` (same parser family/version baseline as the
analyzer contract: ScriptDom `180.154.0`, T-SQL 160). Report parse errors as
generation failures (with line/column/message), never as success.

Required checks beyond parse success:

1. **Structural identity of preserved spans:** structure-plan offsets and
   header/body/suffix slices reproduce `OriginalScript` and the request body
   span byte-for-byte; generated header/suffix equal the original slices; the
   embedded dynamic SQL body equals the original body text after literal
   unescaping (Mode A; for future Mode B, unmodified regions still match the
   plan); source mappings (when present) point to the exact preserved and
   generated regions.
2. **Wrapper shape:** exactly one well-formed `sp_executesql` execution per
   planned variant; declaration count/names match the plan; every declared
   variable is `NVARCHAR(MAX)`; every declared parameter name is unique
   (case-insensitive); every binding corresponds to a declaration; declared
   names/types/OUTPUT match both the parameter plan and the validated source
   procedure-parameter AST metadata in declaration order; no undeclared
   identifier is referenced in the generated wrapper.
3. **Inner SQL validation:** extract the generated dynamic SQL string
   (Mode A: the constant literal content; Mode B: each emitted variant) and
   parse it with `TSql160Parser`; verify zero parse errors and no validation
   failure. Verify every referenced variable/parameter is either bound as a
   declared parameter or declared inside that dynamic batch **using the
   full-body AST scan from Section 8A** (model usages alone are incomplete);
   flag any closure violation. Re-run the Section 8A scope-sensitivity gate on
   the reparsed inner SQL so no gated construct can slip through assembly.
4. **Escape and injection check:** confirm literal escaping generated exactly
   the planned SQL text (no stray quotes/terminators), the literal expression
   is built only from national string literals and `NVARCHAR(MAX)` casts
   joined by `+` with the final/intermediate expression max-typed, no
   parameter values appear in generated literals, and no user input was
   interpolated into wrapper text.
5. **Plan conformance:** every planned edit is present exactly once; only
   planned spans differ; no overlap; generated variable names do not collide
   with source/parameter names discovered by the full AST scan; the
   parameter-definitions variable/assignment and its decoded text match the
   plan and reparse as valid parameter definitions.
6. **Procedure/header invariants:** the procedure wrapper type/name/schema and
   parameter list match the request; whole-body preservation is complete
   (no missing/extra statements); module SET-option metadata and permission
   verification preconditions from Section 8A were satisfied; header/suffix
   preservation and deployment settings are consistent.
7. **Diagnostics:** validation failures become error diagnostics; any
   successful result carries no unresolved errors and retains warnings.

Parsing alone is **not** proof of semantic equivalence: it verifies syntax
and structural invariants only. Semantic preservation rests on
preserve-by-construction, conservative eligibility (including the Section 8A
scope-sensitivity and whole-body gates), explicit authorization of any
transformation, parameter-closure checks, and contract tests (future) — never
on executing SQL. Schema compatibility, collation/case-sensitivity,
query-plan/performance changes, data-dependent behavior, permissions/ownership
chaining, creation-time module SET settings, compile-time error behavior, and
caller-visible exit state remain outside static validation and are documented
risks (Sections 8A.6 and 11).

## 10. Output and Diagnostics Contract

**Proposed public result shape** (new namespace `GenerateDynamicSql.Models.
DynamicSql`; naming approval-required):

```csharp
public enum DynamicSqlGenerationStatus
{
    Succeeded,               // valid SQL emitted, no warnings
    SucceededWithWarnings,   // valid SQL emitted, warnings recorded
    RequiresManualReview,    // no SQL emitted; review required
    Rejected,                // no SQL emitted; invalid/unsupported input/model/options
    Failed                   // no SQL emitted; unexpected assembly/output-validation failure
}

public sealed class DynamicSqlGenerationResult
{
    public required DynamicSqlGenerationStatus Status { get; init; }
    public required DynamicSqlGenerationEligibility Eligibility { get; init; }
    public string? GeneratedSql { get; init; } // non-null only for Succeeded/SucceededWithWarnings
    public IReadOnlyList<DynamicSqlGeneratedParameterInfo> Parameters { get; init; }
    public IReadOnlyList<DynamicSqlGenerationDiagnostic> Diagnostics { get; init; }
    public IReadOnlyList<DynamicSqlSourceMapping> SourceMappings { get; init; }
    public IReadOnlyList<string> Errors { get; init; }        // convenience view
    public IReadOnlyList<string> Warnings { get; init; }      // convenience view
    public IReadOnlyList<string> ManualReviewItems { get; init; }
}
```

- `Parameters` exposes the planned/declared parameters (name, source kind,
  data type/length/MAX/precision/scale, `IsOutput`, whether declared and
  bound in the generated dynamic SQL) as generator-specific immutable
  metadata; it references/reproduces only what is needed by consumers and
  does not replace `Analysis.Parameters`. Existing legacy
  `SqlParameterDefinition`/`DynamicSqlResult` are not reused.
- `GeneratedSql` is the complete generated script (preserving wrapper by
  default). Whether an option emits a body-only script instead is an
  approval-required product decision; default recommendation: preserve full
  procedure wrapper, matching existing legacy output behavior.
- `DynamicSqlSourceMapping` (optional but recommended): original span →
  generated span for preserved/inserted/transformed regions; useful for
  diagnostics/tests and future editors. It must not be required to interpret
  the SQL.
- Diagnostics model:

```csharp
public enum DynamicSqlDiagnosticSeverity { Information, Warning, Error }
public enum DynamicSqlDiagnosticKind
{
    Validation, Eligibility, UnsupportedConstruct, ManualReview,
    ParameterSafety, Assembly, OutputValidation, Internal
}

public sealed class DynamicSqlGenerationDiagnostic
{
    public required string Code { get; init; }      // stable code, e.g. DSG001...
    public required DynamicSqlDiagnosticKind Kind { get; init; }
    public required DynamicSqlDiagnosticSeverity Severity { get; init; }
    public required string Message { get; init; }
    public int? ScopeId { get; init; }
    public int? PredicateId { get; init; }
    public int? FragmentId { get; init; }
    public string? ParameterName { get; init; }
    public string? ConstructName { get; init; }     // e.g. "MERGE", "FunctionCallSetClause"
    public bool RequiresManualReview { get; init; }
}
```

### Status semantics and invariants

| Status | Meaning | `GeneratedSql` |
| --- | --- | --- |
| `Succeeded` | All checks passed; `Ready`; no warnings | non-null |
| `SucceededWithWarnings` | All checks passed; `ReadyWithWarnings`; warnings recorded (e.g. preserved partial constructs) | non-null |
| `RequiresManualReview` | Safety/eligibility gate stopped generation; diagnostics explain required review (construct/scope/fragment IDs) | **null** |
| `Rejected` | Invalid request/model/correspondence/options or invalid original SQL; error diagnostics present | **null** |
| `Failed` | Unexpected internal/assembly/output-validation failure; error diagnostic present | **null** |

- Never return apparently valid SQL for a non-success status. Result
  construction enforces `GeneratedSql != null` iff status is `Succeeded` or
  `SucceededWithWarnings`, and `Errors` non-empty for `Rejected`/`Failed`.
- Public `Generate` should not throw for expected validation failures (they
  return `Rejected`/`RequiresManualReview`); `ArgumentNullException` may be
  thrown for a null request consistent with existing public APIs. Unexpected
  pipeline exceptions are converted to `Failed` with an error diagnostic (no
  SQL); catastrophic runtime exceptions may propagate. No partial result.
- Diagnostics are stable-code, user-readable, and deterministic for identical
  inputs. Scope-sensitivity diagnostics (Section 8A) identify the construct
  via `ConstructName` with a stable `DSG...` code; `RequiresManualReview`
  diagnostics explain which scope/permission/SET-option gate failed; warnings
  describe constructs preserved only by the whole-body invariant and never
  imply a known semantic change was accepted.

## 11. Unsupported SQL Constructs and Limitations

**Existing documented gaps** (analysis contract Section 10) that the
generator must respect — not assume away:

| Construct/limitation | Generator behavior | Rationale |
| --- | --- | --- |
| MERGE target/actions | Mode A: `RequiresManualReview` (no SQL); never transform | Not modeled; DML metadata/parameter safety cannot be verified |
| INSERT target/columns | Preserve verbatim in Mode A with warning/closure validation; no transformation | Metadata absent; parameters may still be partly tracked but target handling unverified |
| `OUTPUT` clauses | Preserve verbatim; no transformation | Not modeled |
| Function-call SET clauses (e.g. `.modify()`) and unresolved SET targets | Preserve verbatim; `PartiallyAnalyzed` warning; unresolved → `RequiresManualReview` | Mutator semantics not modeled |
| Table-variable declarations/targets | Preserve inside batch; warning; not scalar-bound; never split scope | No table-variable schema; not scalar parameters |
| DML targets beyond named table/table variable | Preserve with warning if closure passes; unresolved target metadata → `RequiresManualReview` | Target resolution conservative |
| Comma joins / parenthesized join groups | Preserve; warning; no JOIN rewriting in any mode | Partial modeling |
| Non-named/non-derived table sources (TVF, OPENJSON, PIVOT, etc.) | Preserve; warning; no transform | Conservative partial modeling |
| Unqualified/ambiguous columns | Preserve; warning; no rewrite of affected scopes/fragments | Ambiguous attribution |
| CTE/UNION lineage | Preserve wrappers/scopes; no lineage inference or cross-boundary edits | Separate root scopes, no synthetic linkage |
| Dynamic SQL strings inside procedure | Preserve verbatim; opaque; no rewrite/analysis inside | Static analysis cannot see runtime SQL |
| Case-sensitive collations | All matching case-insensitive; warn when relevant? Model does not track collation; preserve only | Not modeled |
| `RETURN` statements | Initial release: `RequiresManualReview` (no SQL) | Not modeled; automatic rewrite deferred and must be explicit/validated |
| Reference-only parameters/variables | `RequiresManualReview` if needed for binding | No type declaration available |
| `TSql160Parser`/ScriptDom version coverage | Only syntax accepted by `TSql160Parser`; parse errors reject/review; never assume newer syntax | Parser baseline fixed by project |
| Fragment `Text` vs source spans | Use source spans for preserved text; validate generated text where needed; do not assume equality | Text generated/trimmed; offsets refer to original script |
| Semantic equivalence beyond syntax | Not guaranteed by parse validation; authorization/review required for any rewrite; Section 8A scope gates required | Static tools cannot prove full semantic equivalence |
| Module identity/nesting/error location (`@@PROCID`, `@@NESTLEVEL`, `ERROR_PROCEDURE`, `ERROR_LINE`) | `RequiresManualReview` (no SQL) | Dynamic batch is not the named module; values/line numbers change |
| Entry `@@ROWCOUNT`/`@@ERROR` | `RequiresManualReview` if observable before a prior body statement; otherwise preserved with warning | Wrapper executes before dynamic batch; statement-adjacent sequence preserved |
| `RETURN <value>` / bare `RETURN` | `RequiresManualReview` (no SQL) | Value form illegal in `sp_executesql`; bare form exits batch only; module return code not propagated |
| Creation-time `ANSI_NULLS`/`QUOTED_IDENTIFIER` unavailable/mismatched; `SET ANSI_NULLS`/`SET QUOTED_IDENTIFIER` in body | `RequiresManualReview` (no SQL) | Captured at procedure creation; nested dynamic parse/execute behavior differs |
| Ownership chaining / caller permissions not verified | `RequiresManualReview` (no SQL); passes only with explicit caller/deployment verification | Dynamic SQL has no owner; ownership chaining does not apply |
| Table-valued/cursor/user-defined-type parameters | `RequiresManualReview` initially | Model lacks READONLY/table-type/`VARYING`/type-kind metadata |
| `EXECUTE AS`/`REVERT` in body; non-temp DDL/admin statements | `RequiresManualReview` initially | Security-context scope/stack and administrative/compile/permission effects not modeled |
| Temp tables/table variables/local cursors/transactions/SET options/control flow | Preserved by whole-body invariant → `ReadyWithWarnings` where applicable; partial-body use is out of scope | Scope/drop/restore boundaries align with procedure boundary only for complete body |
| Nested `EXEC`/dynamic SQL (`EXEC(@sql)`, `EXEC sp_executesql`) | Preserve verbatim; opacity warning + permission precondition; never rewrite inside | Nested dynamic text opaque; nesting/permission effects differ |
| Schema/compile-time resolution, caller-visible exit state, metadata/dependencies, plan caching | Documented residual limitations; not statically gateable | Dynamic batch compiled separately; catalog dependencies/permissions not modeled |

Future construct support must start in the Analysis Model/analyzer (with
analyzer review/tests outside this task) and then be granted an explicit
eligibility rule; the generator must not infer missing semantics from raw
AST during generation. The Section 8A full-source AST scan is a fail-closed
eligibility/closure verification layer, not semantic re-analysis: it may only
narrow eligibility and validate variable closure; it never derives join,
predicate, schema, or type semantics and never fills Analysis Model metadata.

## 12. C# Code Generator Compatibility

**Proposed safe decision:** both future generators are independent consumers
of the same immutable `SqlJoinUsageAnalysisResult`; neither depends on the
other, and the Analysis Model/Analyzer depend on neither.

| Responsibility | Owner |
| --- | --- |
| Parsing, scope/JOIN/predicate/fragment/parameter/DML analysis, status/confidence | SQL Analyzer / Analysis Model (exclusive) |
| Request validation, SQL eligibility, SQL reconstruction/edits, `sp_executesql` parameter declaration/binding, SQL assembly, SQL reparse validation, SQL diagnostics | Dynamic SQL Generator (`Generation/DynamicSql/`, `Models/DynamicSql/`) |
| C# types/methods, ADO.NET/SqlClient parameters/commands, C# type mapping/nullability, code formatting, C# compilation validation | Future C# Code Generator (separate folder/namespace) |

- **Shared:** Analysis Model types and enums only. Both generators may read
  the same snapshot independently; results are separate generator-specific
  models (do not share `DynamicSqlGenerationResult` or option/status types
  with C# generation).
- **Do not share prematurely:** no common generation framework, base
  pipeline, diagnostic hierarchy, or parameter-planning layer until two real
  implementations show identical needs. Small duplication is preferred over
  coupling.
- **May share later only if proven identical and generator-neutral:** e.g., a
  pure analysis-snapshot referential-integrity validator or source
  correspondence helper; even then it takes only Analysis Model/string inputs
  and lives in a neutral location, never referencing either generator's
  result models.
- **Must remain generator-specific:** SQL text templates, `sp_executesql`
  semantics, RETURN handling, SQL reparse validation; C# syntax/type mapping,
  `SqlParameter` construction, C# compilation concerns.
- **No regeneration/re-analysis coupling:** the C# generator must not invoke
  the Dynamic SQL Generator or vice versa; the Analyzer must not know either
  exists.
- **Generator-side reparse is not semantic analysis:** the source
  correspondence, scope-sensitivity gating, closure, and output validation
  parses in Sections 4, 8A, and 9 are fail-closed eligibility/verification
  checks only; they never populate Analysis Model metadata or derive
  join/predicate/schema semantics.
- Adding `DynamicSql/*` types must not modify or become referenced by
  `Models/Join`, `Models/Results/Join`, `Analysis/Join`, or
  `Pipelines/SqlJoinAnalysisPipeline`.

**Approval-required:** confirm that no shared generation utilities project/
folder is created in the initial implementation.

### Shared-model compatibility and future C# readiness (2026-12-20 hardening review)

- The Phase 1 hardening review modified no files under `Models/Join/`,
  `Models/Results/Join/`, `Analysis/Join/`, or `Pipelines/`. The Dynamic SQL
  Generator still treats `SqlJoinUsageAnalysisResult` as a read-only snapshot,
  adds no generator-specific state to shared model instances, and requires no
  Dynamic SQL-only fields from the shared contract. Full-source AST
  closure/eligibility checks remain generator-side verification and do not
  populate or redefine shared model semantics.
- **Already supported for C# consumers:** procedure/parameter
  declarations and scalar type metadata (`DataType`, length/`MAX`,
  precision/scale, default text, `OUTPUT`, nullability), query scopes and
  scope relationships, tables/aliases/source kinds, JOIN usage flags, predicate
  trees and fragments (including referenced columns/parameters and optionality
  signals), DML metadata, analysis status/confidence, and source offsets for
  scopes/predicates/fragments/usages.
- **Missing but essential before a general C# Code Generator implementation:**
  result-set/column schema metadata (names, SQL types, nullability) for typed
  result mapping; explicit procedure-parameter declaration order/offsets;
  complete parameter usage and statement/control-flow inventory beyond the
  analyzed query/DML clauses; `RETURN`/return-value metadata; and
  TVP `READONLY`/table-type and cursor `VARYING`/type-kind flags for signature
  mapping (currently fail-closed in the Dynamic SQL path).
- **Missing but safely postponable for an initial fail-closed C# generator:**
  full MERGE/INSERT target/column and `OUTPUT`-clause modeling, CTE/UNION
  lineage, main-model temporary-table/transaction/cursor/error inventories,
  module `ANSI_NULLS`/`QUOTED_IDENTIFIER` metadata, and collation details.
  These can be added after C# generation scope is defined; until then the C#
  generator should preserve/fail closed using the same documented gaps.
- **Generator-specific (must not be added to the shared Analysis Model):**
  C# type/nullability mapping conventions, class/method/using/namespace and
  ADO.NET command construction, C# formatting; and Dynamic SQL
  wrapper/escape/chunking/`sp_executesql` binding mechanics or Dynamic
  SQL-specific eligibility/option/diagnostic models.

## 13. Performance Considerations

**Proposed safe decisions** (practical, no premature optimization):

- **Model reuse:** `SqlJoinUsageAnalysisResult` is immutable in usage; a
  caller may analyze once and run multiple generation requests with different
  options without re-invoking the Analyzer. The generator never mutates the
  model.
- **Complexity:** validation/planning use ID-keyed dictionaries
  (`ScopeId`/`PredicateId`/`FragmentId`/case-insensitive parameter names) so
  model validation and parameter closure are O(scopes + predicates +
  fragments + usages), not repeated linear scans. Source slicing/assembly is
  linear in script/body size via `StringBuilder` with precomputed slices and
  capacity; avoid O(n²) string concatenation and repeated escape passes over
  the same text.
- **Span management:** normalize planned edit spans once in source order and
  check overlaps in one linear pass; never rescan the whole script per
  fragment or predicate.
- **Large procedures / many scopes, predicates, parameters:** avoid building
  a full AST copy per fragment; keep planning data in compact structures.
  Large body chunking for the SQL string prevents a single oversized
  literal; chunking is linear and validated by one reparse.
- **Memory:** peak memory is dominated by the original script, model,
  assembled SQL, and ScriptDom AST during validation parses. Do not keep
  references to parsed AST fragments in results; release ASTs after
  validation. Results contain only generated text, mappings, and diagnostics.
- **Thread safety:** public pipeline entry point uses no mutable shared
  state; request/options/result are immutable snapshots. `TSql160Parser` and
  `Sql160ScriptGenerator` are created per operation and not cached/shared
  across threads unless documented thread-safe by ScriptDom; do not rely on
  thread-safety of parser instances.
- **Caching:** none in the initial design. Callers can cache analysis results
  by script content if profiling shows need; if generator-level caching is
  later added, key on entire request content+options and do not retain ASTs.
- **Extensibility without perf regressions:** syntax validation is centralized
  in one internal ScriptDom helper (parser factory with fixed
  `TSql160Parser(initialQuotedIdentifiers: true)`); upgrading parser versions
  happens in one place. New construct support extends an explicit eligibility
  rule/table (fail-closed by default), not ad hoc scans. Repeated identical
  fragments are preserved (no deduplication). Get correctness and validation
  first; optimize only measured hotspots.

## 14. Proposed Project Folder Structure

**Implemented in Phase 1 (2026-12-20).** The actual structure matches the
planned conventions (`Generation/`, `Models/`, `Models/Results/`) with the
following files. Only `DynamicSqlGenerationPipeline` and the public contracts
are public; all other generator components are internal.

```text
GenerateDynamicSql/
  Generation/
    DynamicSql/                               # new namespace: GenerateDynamicSql.Generation.DynamicSql
      DynamicSqlGenerationPipeline.cs         # public entry point Generate(request)
      DynamicSqlInputValidator.cs             # internal
      DynamicSqlAnalysisValidator.cs          # internal (model integrity + source correspondence)
      DynamicSqlEligibilityEvaluator.cs       # internal
      DynamicSqlScopeSensitivityScanner.cs    # internal full-source AST scope/closure scan (Section 8A)
      DynamicSqlStructurePlanner.cs           # internal (includes internal DynamicSqlFragmentSelector)
      DynamicSqlParameterPlanner.cs           # internal
      DynamicSqlAssembler.cs                  # internal
      DynamicSqlOutputValidator.cs            # internal
      DynamicSqlDiagnosticsBuilder.cs         # internal
      DynamicSqlSourceCorrespondence.cs       # internal ScriptDom validation wrapper (source reparse/anchors)
  Models/
    DynamicSql/                               # public contracts: GenerateDynamicSql.Models.DynamicSql
      DynamicSqlGenerationRequest.cs
      DynamicSqlStoredProcedureInfo.cs
      DynamicSqlGenerationOptions.cs
      DynamicSqlGenerationMode.cs
      DynamicSqlGenerationEligibility.cs
      DynamicSqlGenerationDiagnostic.cs
      DynamicSqlDiagnosticCodes.cs
      DynamicSqlDiagnosticKind.cs
      DynamicSqlDiagnosticSeverity.cs
      DynamicSqlGeneratedParameterInfo.cs
      DynamicSqlSourceMapping.cs
      DynamicSqlSourceMappingKind.cs
    Results/
      DynamicSql/
        DynamicSqlGenerationResult.cs
        DynamicSqlGenerationStatus.cs
```

- Existing legacy files (`Generation/StoredProcedureDynamicSqlGenerator.cs`,
  `Generation/DynamicSqlGenerator.cs`, `Models/DynamicSqlResult.cs`, etc.) and
  `Models/Join/`, `Models/Results/Join/`, `Analysis/Join/`, `Builders/`,
  `Pipelines/` remain unchanged. No shared `Common`/`GenerationFramework`
  folder is introduced.
- `Models/DynamicSql/` holds request/options/diagnostic/support types;
  `Models/Results/DynamicSql/` holds the result type/status, matching the
  existing Join layout (`Models/Join` + `Models/Results/Join`).
- `DynamicSqlSourceCorrespondence` is internal and isolates all
  `TSql160Parser` use for source/output validation (plus inner-SQL parse) so
  parser configuration is centralized.
- The file/type/namespace names above were implemented as listed; the
  naming-approval items in Sections 14/16 are resolved for Phase 1.

## 15. Implementation Phases and Dependencies

Implementation order (each phase adds contract/verification without touching
higher layers):

**Phase 1 status (2026-12-20): phases 1–6 implemented** in
`Generation/DynamicSql/` and `Models/DynamicSql/`/`Models/Results/DynamicSql/`.
Phase 7 hardening/contract tests remains pending (representative behavior was
verified only through an external temporary in-memory harness; no repository
test project/runner or database/SQL execution was used). Phases 8–10 are
deferred/approval-required. The original phase plan follows:

1. **Public contracts (no behavior).** Add request, procedure metadata,
   options, enums, result, parameter info, diagnostic, mapping models in
   `Models/DynamicSql` and `Models/Results/DynamicSql`. Depends on nothing;
   names need the naming approval above.
2. **Input + analysis validation.** `DynamicSqlInputValidator`,
   `DynamicSqlAnalysisValidator`, source correspondence parse wrapper.
   Depends on phase 1; can be tested with captured analysis results without
   the Analyzer.
3. **Eligibility assessment.** `DynamicSqlEligibilityEvaluator`,
   `DynamicSqlScopeSensitivityScanner` (full-source AST scope-sensitivity and
   parameter/variable closure scan, Section 8A), and diagnostic builder,
   including Mode A construct matrix (Section 8) plus scope gates, RETURN /
   MERGE / parameter-metadata / module SET-option / permission-precondition
   rules. Depends on phases 1–2.
4. **Structure planning + Mode A preservation plan.** Whole-body source
   correspondence (single procedure wrapper, complete `StatementList`,
   header/suffix), ordered preserve plan, no text edits. Depends on 2–3.
5. **Parameter declaration/binding planning.** Closure rules using the
   Section 8A full-body scan (not model usages alone), type validation,
   duplicate/collision checks, OUTPUT handling, TVP/cursor/user-type gates,
   deterministic ordering; reject/manual-review on missing metadata. Depends
   on 1–4.
6. **Assembly + output validation (Mode A).** Wrapper emission, escaping/
   chunking, generated script reparse, inner dynamic SQL reparse, preserved
   span equality, diagnostics; `DynamicSqlGenerationPipeline` composes
   phases 1–6 and returns result (no legacy API changes). Depends on 1–5.
7. **Hardening and contract tests** (future task): negative cases for invalid
   models, collisions, missing params, parse failures, partial/ambiguous
   constructs, large-body chunking, OUTPUT and no-binding cases; legacy APIs
   regression-checked. Depends on 1–6.
8. **Mode B (deferred/deferred-approved):** explicit optional-predicate
   authorization, Boolean proof, conditional constant assembly/variants,
   per-variant parameter closure, validation. Depends on Mode A stable
   (phases 1–7) and approval.
9. **Future analyzer-driven extensions (outside this design):** RETURN
   modeling/validated lowering, MERGE/INSERT/DML gaps, new constructs; each
   requires analyzer/model work and eligibility rules. No generator may
   bypass the analyzer.
10. **Legacy cleanup (approval-required, not part of initial implementation):**
    mark obsolete/remove `StoredProcedureDynamicSqlGeneratorOld`,
    `DynamicSqlBuilder` dead code, or migrate legacy callers to new API only
    after compatibility review.

No phase modifies `Analysis/`, `Models/Join/`, `Models/Results/Join/`,
`Pipelines/SqlJoinAnalysisPipeline.cs`, or test/diagnostic runners.

## 16. Architectural Decisions and Alternatives Considered

### Decisions made in this design

| # | Decision | Status |
| --- | --- | --- |
| 1 | Dedicated immutable `DynamicSqlGenerationRequest` is the primary input (contains analysis result + original script + minimal procedure metadata + options); not `TSqlFragment`, `SqlParseResult`, or report models. | Safe decision |
| 2 | Original SQL text is canonical; hybrid preservation-first reconstruction (Approach C); preserve byte-for-byte, edit only planned validated spans; fresh wrapper template only. | Safe decision |
| 3 | Nine responsibilities are internal logical stages with small stateless components; only pipeline entry point and models are public. | Safe decision |
| 4 | Mode A (`PreserveSemantics`) is the initial release mode; Mode B deferred to a later approved phase with explicit per-fragment authorization and independent Boolean proof; Mode C (optimization/JOIN removal) deferred/not exposed. Whole-body preservation only (Section 8A). | Safe / confirm scope |
| 5 | Fail-closed eligibility with generator-specific `Ready`/`ReadyWithWarnings`/`RequiresManualReview`/`Rejected` and result statuses; options cannot override hard gates; no SQL emitted on non-success. | Safe decision |
| 6 | Parameter metadata sourced from `Analysis.Parameters`, cross-checked against the Section 8A wrapper AST scan/module metadata; keep names/OUTPUT/types; generated names use reserved prefix with collision checks against all source names; parameter closure validated per emitted SQL by the full-body AST scan and all runtime values bound, never concatenated. | Safe decision |
| 7 | Mandatory output validation: `TSql160Parser` reparse of full generated script plus inner dynamic SQL, structural/binding/preservation checks; parsing is not semantic proof; never execute SQL. | Safe decision |
| 8 | Legacy generation/parsing APIs untouched; new types live in separate `Generation/DynamicSql` and `Models/DynamicSql` namespaces; no dependency from Analyzer/Analysis Model to generators. | Safe decision |
| 9 | No shared generation framework with the future C# Code Generator; share only the Analysis Model; revisit sharing only after two real implementations. | Safe decision |
| 10 | `RETURN` present in body → initial `RequiresManualReview` (no SQL); no automatic legacy-like RETURN rewrite. | Safe / confirm behavior |
| 11 | Large preserved body embedded as safely chunked constant literals; only generator-trusted constant concatenation. | Safe decision |
| 12 | Execution-scope review: whole-body `sp_executesql` is conditionally viable, not universally semantics-preserving; Section 8A scope-sensitive construct inventory and hard gates apply to every request. | Safe decision |
| 13 | Generator-side full-source AST scope-sensitivity and parameter/variable closure scan is mandatory because the Analysis Model alone is insufficient (clause-limited usages; no control-flow/scope/module metadata); scan may only narrow eligibility and validate closure, never re-analyze/rewrite or bypass the analyzer. | Safe decision (implementation approach approval-required) |
| 14 | Initial Mode A requires caller-supplied `ANSI_NULLS` and `QUOTED_IDENTIFIER` module settings (both ON) and a deterministic validated way to establish them in generated scripts; missing/mismatched/off → `RequiresManualReview`. | Safe / confirm request addition |
| 15 | Ownership chaining does not apply to dynamic SQL; initial Mode A requires explicit caller/deployment permission verification acknowledgement or returns `RequiresManualReview`. | Safe / confirm request option |
| 16 | Known scope-induced semantic changes always produce `RequiresManualReview` (no SQL); warnings are reserved for constructs preserved by the whole-body invariant and existing preserved partial/opaque analysis. | Safe decision |
| 17 | Initial `RequiresManualReview` hard gates include `RETURN`, `@@PROCID`, `@@NESTLEVEL`, `ERROR_PROCEDURE`, `ERROR_LINE`, entry-reaching `@@ROWCOUNT`/`@@ERROR`, in-body `SET ANSI_NULLS`/`QUOTED_IDENTIFIER` and batch-control SET options, in-body `EXECUTE AS`/`REVERT`, TVP/cursor/user-defined-type parameters, unresolved/reference-only variables, and non-temp DDL/admin statements. | Safe / confirm scope |

### Alternatives considered and rejected (for the new generator)

- **Use legacy `SqlParseResult`/`SqlParameterExtractor` as primary input:**
  duplicates/diverges from the Analysis Model, lacks scopes/predicates/
  fragments/status, and would make two discovery paths. Rejected (legacy
  retained only for compatibility).
- **Use `SqlJoinReport`:** join-centric projection only; lacks scopes,
  predicates, fragments, parameters, DML. Rejected.
- **Always whole-body text template only (Approach A without hybrid
  safeguards):** simplest for Mode A but insufficient for future fragment
  selection and unsafe if offsets are treated as ownership; combine with
  validated hybrid rules. Rejected as standalone strategy.
- **Full ScriptDom AST reconstruction (Approach B):** high complexity and
  semantic/text loss risk for unsupported syntax and comments; model does not
  populate all AST nodes. Rejected as primary; only `TSql160Parser` used for
  validation/anchoring and optional future fragment regeneration under
  validated edits.
- **Extend legacy `DynamicSqlGenerator`/`StoredProcedureDynamicSqlGenerator`
  signatures with analysis parameters:** breaks/overloads public API and
  conflates legacy behavior (`@SQL`, unconditional RETURN rewrite, no gates)
  with new contract. Rejected; new pipeline/types instead.
- **Expose public stage interfaces/DI or a shared generator framework now:**
  unnecessary abstraction; internal static stages are independently testable
  and simpler. Rejected.
- **Automatic optimization/removal in initial release:** prohibited without
  explicit reviewed transformation; deferred. Rejected.
- **Treat whole-body `sp_executesql` wrapping as universally semantics-
  preserving:** rejected because module identity/nesting/error-line/module
  return code, entry/exit `@@ROWCOUNT`/`@@ERROR`, creation-time SET options,
  ownership chaining, TVP/cursor/parameter metadata, and error/compile
  boundaries can change behavior (Section 8A). Whole-body preservation is
  conditionally viable only with the Section 8A gates.
- **Compute execution-scope eligibility and closure from the Analysis Model
  alone:** rejected because model parameter usages are clause-limited and the
  model has no scope/control-flow/module/permission metadata; the full-source
  AST eligibility/closure scanner is required (verification only, not semantic
  re-analysis).
- **Use warnings for known scope-induced semantic changes (for example
  `@@PROCID`/`@@NESTLEVEL`/`ERROR_LINE` differences or ownership chaining):**
  rejected; warnings must not hide known semantic changes, so those constructs
  are hard `RequiresManualReview` gates.
- **Modify Analyzer/Analysis Model to fill gaps as part of generator work:**
  out of scope; generator fails closed/preserves; future model enhancements
  are separate tasks.

### Approval-required decisions (non-blocking for this document)

1. Final public naming/namespaces/folder paths for the new pipeline, request,
   result, options, and models (Section 14).
2. Default output shape: complete procedure script preserving wrapper
   (recommended, matches legacy behavior) vs. body-only script option.
3. Confirmation that Mode B is deferred past initial Mode A and Mode C is not
   exposed initially.
4. Initial `RETURN` policy (`RequiresManualReview`, no SQL) vs. investing in
   a validated, opt-in RETURN-lowering feature later.
5. Whether `DynamicSqlSourceMapping` is included in the first public result
   or deferred.
6. Whether/when to mark legacy `StoredProcedureDynamicSqlGeneratorOld` and
   dead `DynamicSqlBuilder` obsolete or remove them; and whether a body-only
   legacy option is needed.
7. Section 8A request additions (`AnsiNullsOn`, `QuotedIdentifierOn`,
   `CallerPermissionsVerified`) and the generated-script mechanism for
   establishing creation-time `SET ANSI_NULLS`/`SET QUOTED_IDENTIFIER`
   settings (for example validated preamble/batches vs requiring them in the
   preserved input script).
8. Confirmation of the Section 8A initial hard-gate list, warning
   classification, and exclusion of `ANSI_NULLS OFF`/`QUOTED_IDENTIFIER OFF`
   modules from initial Mode A.
9. Whether the generator-side full-source AST scope/closure scanner is owned
   by the generator initially (recommended) or deferred in favor of future
   Analysis Model/analyzer extensions; and confirmation that it is treated as
   fail-closed eligibility verification, not analyzer replacement.
10. Prioritization of future Analysis Model extensions (complete variable
    usages/declarations, parameter READONLY/table-type/`VARYING`/offsets,
    statement/control-flow/cursor/temp-table inventory).

None of these is an architectural blocker; all defaults above follow existing
conventions and safety rules.

## 17. Phase 1 Hardening Review (2026-12-20)

Applied after the initial Mode A implementation and before any SQL Server
runtime validation. The review remained preservation-only (no JOIN/predicate
rewriting, optimization, partial-body generation, Mode B/C, or RETURN
lowering) and did not change the Analyzer, shared Analysis Model, or legacy
APIs.

### Verified defects and fixes

1. **Literal concatenation truncation risk (critical).** Chunked national
   literals (`N'chunk1' + N'chunk2' ...`) were bounded non-MAX `nvarchar`
   operands; SQL Server expression typing can cap the concatenation result at
   the non-LOB limit and silently truncate before assignment to an
   `NVARCHAR(MAX)` variable. Fixed by emitting
   `CAST(N'<first chunk>' AS NVARCHAR(MAX)) + N'<next>' ...`, making the
   left-associative chain max-typed throughout. Both body and parameter
   definition literals use this encoding.
2. **Parameter definitions cannot be cast expressions in `EXEC`.** Passing a
   cast/chunked expression directly as the second `sp_executesql` argument is
   invalid T-SQL (`EXECUTE` accepts variables/constants, not scalar
   expressions). Fixed by generating a second collision-free
   `NVARCHAR(MAX)` variable for parameter definitions, assigning it with the
   max-typed literal expression, and passing the variable to
   `sys.sp_executesql`. Wrapper shape is now three statements without
   transferred parameters and five with them.
3. **Malformed Analysis Model could fail instead of reject.** Duplicate or
   null parameter names in `Analysis.Parameters` could trigger an internal
   dictionary exception after diagnostics were recorded, returning `Failed`
   instead of `Rejected`. Fixed with defensive indexing and rejection
   short-circuiting between validation stages.
4. **Order-dependent predicate-parent validation.** Predicate parent scope and
   span-containment checks were skipped when a child predicate appeared before
   its parent in the model collection. Fixed with a complete second-pass
   validation over all indexed predicates.
5. **Type-metadata snippet correspondence hardening.** A model `DataType`
   string containing trailing SQL could parse as the same type in the snippet
   checker and be accepted. The snippet validator now also requires the exact
   expected procedure-body shape, so extra SQL text fails correspondence.
6. **Output validation independence.** Output validation now additionally
   verifies: max-typed literal expressions (including `CAST(... AS
   NVARCHAR(MAX))` decode support), parameter-definition variable declaration
   and assignment, request body-span vs complete body slice, structure-plan
   offset/slice identity, source-mapping bounds and slice correspondence,
   parameter-plan order/type/`OUTPUT`/metadata against the AST-scanned
   procedure parameters, and collision-free generated variable names.
7. **Deterministic diagnostic ordering.** Temporary-table external-reference
   and missing-parameter-plan failure diagnostics are now emitted in stable
   sorted order rather than hash-set iteration order.

### Guarantees and boundaries

- **String construction/truncation:** body and definitions decoded from the
  generated AST equal their planned source text byte-for-byte; every chunk is
  a valid national literal with `'` doubled; chunks are at most 4000 UTF-16
  code units with surrogate-pair boundary backoff; CRLF/LF, comments,
  whitespace, quotes, and Unicode content are preserved; only
  generator-emitted constant text is concatenated, never parameter values.
- **Parameter transfer:** only referenced scalar procedure parameters are
  declared/bound in AST declaration order with source spelling, canonical
  validated types (length/MAX/precision/scale), and `OUTPUT` on both
  definition and `@p = @p OUTPUT` binding. Unused parameters are omitted;
  locals/table variables/local cursors remain in the batch; TVP/`READONLY`,
  cursor, and non-`sysname` UDT parameters fail closed; closure failures and
  collisions fail closed.
- **AST scanner/eligibility:** Section 8A hard gates remain unchanged and
  fail closed; unclassified statements gate; warnings only cover preserved
  whole-body/opaque/partial constructs; `RequiresManualReview`/`Rejected`
  never return SQL.
- **Source preservation/mapping:** original source remains canonical;
  header/body/suffix are exact slices; partial-body extraction cannot reach
  assembly; mappings cover header, wrapper, embedded body expression, and
  non-empty suffix; mappings remain valid with chunking.
- **Output validation boundary:** successful reparse and structural checks are
  syntax/structure/preservation verification only, not semantic or SQL Server
  execution proof. No database was accessed and no SQL was executed.

### Remaining limitations (unchanged or documented)

- SQL Server runtime compatibility, permissions/ownership chaining,
  creation-time `ANSI_NULLS`/`QUOTED_IDENTIFIER` deployment establishment,
  error/transaction boundaries, compile-time resolution, and query-plan
  behavior remain caller/deployment responsibilities and are not proven.
- Nested `EXEC`/dynamic SQL text remains opaque; case-sensitive collation
  behavior is not modeled; Mode B/C, `RETURN` lowering, partial-body
  generation, and the C# Code Generator remain unimplemented.
- Shared Analysis Model gaps remain as documented in Section 12 and the
  analysis contract; none blocks preservation-only Mode A because closure and
  scope gates are verified generator-side.
