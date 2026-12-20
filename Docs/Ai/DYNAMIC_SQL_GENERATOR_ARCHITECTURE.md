# Dynamic SQL Generator — Architecture and Technical Design

Last updated: 2026-12-19

Status: **proposed architecture only**. No Dynamic SQL Generator, C# Code
Generator, analyzer, analysis-model, or legacy-generator code is changed or
implemented by this document. Existing behavior is unchanged.

Related documents:

- `Docs/Ai/PROJECT_CONTEXT.md` — repository orientation and working rules.
- `Docs/Ai/ANALYSIS_MODEL_CODE_GENERATION_CONTRACT.md` — generator-facing
  analysis-model contract, safety invariants, and documented gaps.
- `Docs/Ai/JOIN_USAGE_ANALYSIS.md` — analyzer/model semantics, limitations,
  and performance notes.
- `Docs/Ai/CHANGELOG.md` — change history.

Labels used below:

- **Existing** — present in the repository today.
- **Proposed** — design to be implemented in a future task.
- **Safe decision** — follows from project rules and the analysis contract.
- **Approval-required** — a public API/product decision to confirm before
  implementation; none blocks this document.
- **Deferred** — explicitly outside the initial implementation.

## 1. Architecture Overview

The generator transforms an analyzed SQL Server stored procedure into a
parameterized Dynamic SQL representation (`sp_executesql`) while preserving
SQL semantics. The Analyzer and Analysis Model remain unchanged and do not
depend on the Generator.

```text
Stored procedure SQL + Analysis Model snapshot + StoredProcedure metadata
                    |
                    v
     DynamicSqlGenerationPipeline (public orchestrator)
                    |
   1 input validation
   2 analysis-model validation
   3 eligibility assessment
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
   as fully supported.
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
- `Options` (**proposed**): `Mode` (`PreserveSemantics` initially; Mode B
  options added later), `ValidateOutput` (always true in practice; no opt-out
  exposed), `ChunkLargeSqlLiterals` (default true), `IncludeSourceMappings`
  (default true/false pending approval), generated-variable prefix (default
  `@__GDS_`), and optional future `SelectedOptionalPredicateIds` for Mode B.
  Options may narrow generation but may not bypass validation, eligibility,
  or safety gates.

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
  constant literals (`N'chunk1' + N'chunk2' ...`) joined at assembly time;
  only generator-emitted constant text is concatenated, never parameter
  values. Chunk boundaries are chosen safely (e.g., by source characters
  while respecting escape pairs/tokens) and the assembled script is reparsed.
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
  require manual review.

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

All warnings/manual-review decisions carry structured diagnostic entries with
scope/fragment/predicate IDs where available; statuses are never silently
upgraded to success.

## 9. SQL Assembly and Validation

### Assembly strategy

- The structure plan is immutable and ordered; assembly uses `StringBuilder`
  with precomputed validated slices and a deterministic layout (stable line
  endings within generated text; preserved spans retain original bytes).
- **Mode A layout (conceptual):**
  1. Original header slice `OriginalScript[0..BodyStartOffset)`.
  2. Generated dynamic-SQL variables (`DECLARE @__GDS_Sql NVARCHAR(MAX);`).
  3. Assignment of the preserved original body as one or more escaped
     `N'...'` literals joined by `+` when chunking is required.
  4. `EXEC sys.sp_executesql @__GDS_Sql [, N'<parameter definitions>',
     <parameter bindings>];` only when bindings exist; no empty definition
     argument when there are none.
  5. Original suffix slice.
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

1. **Structural identity of preserved spans:** generated header/suffix equal
   the original slices; the embedded dynamic SQL body equals the original
   body text after literal unescaping (Mode A; for future Mode B, unmodified
   regions still match the plan).
2. **Wrapper shape:** exactly one well-formed `sp_executesql` execution per
   planned variant; every declared parameter name is unique
   (case-insensitive); every binding corresponds to a declaration; declared
   names/types/OUTPUT match the parameter plan; no undeclared identifier is
   referenced in the generated wrapper.
3. **Inner SQL validation:** extract the generated dynamic SQL string
   (Mode A: the constant literal content; Mode B: each emitted variant) and
   parse it with `TSql160Parser`; verify zero parse errors and no validation
   failure. Verify every referenced variable/parameter is either bound as a
   declared parameter or declared inside that dynamic batch; flag any closure
   violation.
4. **Escape and injection check:** confirm literal escaping generated exactly
   the planned SQL text (no stray quotes/terminators), no parameter values
   appear in generated literals, and no user input was interpolated into
   wrapper text.
5. **Plan conformance:** every planned edit is present exactly once; only
   planned spans differ; no overlap; generated variable names do not collide
   with source/parameter names.
6. **Diagnostics:** validation failures become error diagnostics; any
   successful result carries no unresolved errors and retains warnings.

Parsing alone is **not** proof of semantic equivalence: it verifies syntax
and structural invariants only. Semantic preservation rests on
preserve-by-construction, conservative eligibility, explicit authorization of
any transformation, parameter-closure checks, and contract tests (future) —
never on executing SQL. Schema compatibility, collation/case-sensitivity,
query-plan/performance changes, and data-dependent behavior remain outside
static validation and are documented risks.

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
  inputs.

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
| Semantic equivalence beyond syntax | Not guaranteed by parse validation; authorization/review required for any rewrite | Static tools cannot prove full semantic equivalence |

Future construct support must start in the Analysis Model/analyzer (with
analyzer review/tests outside this task) and then be granted an explicit
eligibility rule; the generator must not infer missing semantics from raw
AST during generation.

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
- Adding `DynamicSql/*` types must not modify or become referenced by
  `Models/Join`, `Models/Results/Join`, `Analysis/Join`, or
  `Pipelines/SqlJoinAnalysisPipeline`.

**Approval-required:** confirm that no shared generation utilities project/
folder is created in the initial implementation.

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

**Proposed only — no files are created by this task.** Reuses existing
folder conventions (`Generation/`, `Models/`, `Models/Results/`):

```text
GenerateDynamicSql/
  Generation/
    DynamicSql/                               # new namespace: GenerateDynamicSql.Generation.DynamicSql
      DynamicSqlGenerationPipeline.cs         # public entry point Generate(request)
      DynamicSqlInputValidator.cs             # internal
      DynamicSqlAnalysisValidator.cs          # internal (model integrity + source correspondence)
      DynamicSqlEligibilityEvaluator.cs       # internal
      DynamicSqlStructurePlanner.cs           # internal
      DynamicSqlFragmentSelector.cs           # internal
      DynamicSqlParameterPlanner.cs           # internal
      DynamicSqlAssembler.cs                  # internal
      DynamicSqlOutputValidator.cs            # internal
      DynamicSqlDiagnosticsBuilder.cs         # internal
      DynamicSqlSourceCorrespondence.cs       # internal ScriptDom validation wrapper (source reparse/anchors)
      (optional later: Planning/ internal plan records, DynamicSqlSyntaxServices.cs)
  Models/
    DynamicSql/                               # new public contracts: GenerateDynamicSql.Models.DynamicSql
      DynamicSqlGenerationRequest.cs
      DynamicSqlStoredProcedureInfo.cs
      DynamicSqlGenerationOptions.cs
      DynamicSqlGenerationMode.cs
      DynamicSqlGenerationEligibility.cs
      DynamicSqlGenerationDiagnostic.cs
      DynamicSqlGeneratedParameterInfo.cs
      DynamicSqlSourceMapping.cs
    Results/
      DynamicSql/
        DynamicSqlGenerationResult.cs
        DynamicSqlGenerationStatus.cs
```

- Existing `Generation/*.cs`, `Models/*.cs`, `Models/Join/`,
  `Models/Results/Join/`, `Analysis/Join/`, `Builders/`, `Pipelines/` remain
  unchanged. No shared `Common`/`GenerationFramework` folder is introduced.
- `Models/DynamicSql/` holds request/options/diagnostic/result-support types;
  `Models/Results/DynamicSql/` holds the result type/status, matching the
  existing Join layout (`Models/Join` + `Models/Results/Join`).
- `DynamicSqlSourceCorrespondence` is internal and isolates all
  `TSql160Parser` use for source/output validation (plus inner-SQL parse) so
  parser configuration is centralized.
- **Approval-required:** exact type/namespace/file names above (particularly
  `DynamicSqlGenerationPipeline` vs. another entry-point name and whether
  public models live under `Models/DynamicSql/`).

## 15. Implementation Phases and Dependencies

Future implementation order (each phase should add contract/verification
without touching higher layers):

1. **Public contracts (no behavior).** Add request, procedure metadata,
   options, enums, result, parameter info, diagnostic, mapping models in
   `Models/DynamicSql` and `Models/Results/DynamicSql`. Depends on nothing;
   names need the naming approval above.
2. **Input + analysis validation.** `DynamicSqlInputValidator`,
   `DynamicSqlAnalysisValidator`, source correspondence parse wrapper.
   Depends on phase 1; can be tested with captured analysis results without
   the Analyzer.
3. **Eligibility assessment.** `DynamicSqlEligibilityEvaluator` + diagnostic
   builder, including Mode A construct matrix (Section 8) and RETURN / MERGE /
   parameter-metadata rules. Depends on phases 1–2.
4. **Structure planning + Mode A preservation plan.** Scope/statement tree,
   body span, ordered preserve plan, no text edits. Depends on 2–3.
5. **Parameter declaration/binding planning.** Closure rules, type
   validation, duplicate/collision checks, OUTPUT handling, deterministic
   ordering; reject/manual-review on missing metadata. Depends on 1–4.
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
| 4 | Mode A (`PreserveSemantics`) is the initial release mode; Mode B deferred to a later approved phase with explicit per-fragment authorization and independent Boolean proof; Mode C (optimization/JOIN removal) deferred/not exposed. | Safe / confirm scope |
| 5 | Fail-closed eligibility with generator-specific `Ready`/`ReadyWithWarnings`/`RequiresManualReview`/`Rejected` and result statuses; options cannot override hard gates; no SQL emitted on non-success. | Safe decision |
| 6 | Parameters sourced solely from `Analysis.Parameters`; keep names/OUTPUT/types; generated names use reserved prefix with collision checks; parameter closure validated per emitted SQL; all runtime values bound, never concatenated. | Safe decision |
| 7 | Mandatory output validation: `TSql160Parser` reparse of full generated script plus inner dynamic SQL, structural/binding/preservation checks; parsing is not semantic proof; never execute SQL. | Safe decision |
| 8 | Legacy generation/parsing APIs untouched; new types live in separate `Generation/DynamicSql` and `Models/DynamicSql` namespaces; no dependency from Analyzer/Analysis Model to generators. | Safe decision |
| 9 | No shared generation framework with the future C# Code Generator; share only the Analysis Model; revisit sharing only after two real implementations. | Safe decision |
| 10 | `RETURN` present in body → initial `RequiresManualReview` (no SQL); no automatic legacy-like RETURN rewrite. | Safe / confirm behavior |
| 11 | Large preserved body embedded as safely chunked constant literals; only generator-trusted constant concatenation. | Safe decision |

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

None of these is an architectural blocker; all defaults above follow existing
conventions and safety rules.
