# Dynamic SQL Generator — Developer Usage Guide (Phase 1 / Mode A)

Last updated: 2026-12-20

Status: **Phase 1 (preservation-only Mode A) is implemented.** This guide
describes the public API, request contract, eligibility gates, parameter
transfer, body preservation, diagnostics, unsupported patterns, and validation
guarantees/limitations of the implemented generator. The design rationale is in
`Docs/Ai/DYNAMIC_SQL_GENERATOR_ARCHITECTURE.md` (including Section 8A).

The generator is purely in-memory: it parses and validates with ScriptDom
`TSql160Parser`, assembles SQL text, and reparses the result. It **never executes
SQL and never accesses a database**. Legacy generators and parsing APIs in
`GenerateDynamicSql/Generation/` and `GenerateDynamicSql/Parsing/` are unchanged
and separate from this API.

## Public Surface

- Namespace `GenerateDynamicSql.Generation.DynamicSql`:
  `DynamicSqlGenerationPipeline` with `Generate(DynamicSqlGenerationRequest)`.
  A `null` request throws `ArgumentNullException`; all other outcomes are
  returned as a `DynamicSqlGenerationResult`.
- Namespace `GenerateDynamicSql.Models.DynamicSql`:
  `DynamicSqlGenerationRequest`, `DynamicSqlStoredProcedureInfo`,
  `DynamicSqlGenerationOptions`, `DynamicSqlGenerationMode`,
  `DynamicSqlGenerationEligibility`, `DynamicSqlGenerationDiagnostic`,
  `DynamicSqlDiagnosticKind`, `DynamicSqlDiagnosticSeverity`,
  `DynamicSqlDiagnosticCodes`, `DynamicSqlGeneratedParameterInfo`,
  `DynamicSqlSourceMapping`, `DynamicSqlSourceMappingKind`.
- Namespace `GenerateDynamicSql.Models.Results.DynamicSql`:
  `DynamicSqlGenerationResult`, `DynamicSqlGenerationStatus`.
- Internal stages live in `GenerateDynamicSql/Generation/DynamicSql/`:
  input validation, source correspondence, Analysis Model validation,
  full-source AST scope/closure scanner, eligibility evaluation, structure
  planning/fragment selection, parameter planning, wrapper assembly, output
  validation, and diagnostics construction.

## API Usage

```csharp
using GenerateDynamicSql.Analysis.Join;
using GenerateDynamicSql.Generation.DynamicSql;
using GenerateDynamicSql.Models.DynamicSql;
using Microsoft.SqlServer.TransactSql.ScriptDom;

string originalScript = LoadProcedureScript();
var fragment = new TSql160Parser(initialQuotedIdentifiers: true)
    .Parse(new StringReader(originalScript), out var parseErrors);
if (parseErrors.Count != 0)
    throw new InvalidOperationException("Source SQL does not parse.");

var analysis = new SqlJoinUsageAnalyzer().Analyze(fragment);

var script = (TSqlScript)fragment;
var procedure = script.Batches
    .SelectMany(b => b.Statements)
    .OfType<ProcedureStatementBody>()
    .Single();

var statements = procedure.StatementList.Statements;
int bodyStart = statements[0].StartOffset;
int bodyEnd = statements[^1].StartOffset + statements[^1].FragmentLength;

var request = new DynamicSqlGenerationRequest
{
    OriginalScript = originalScript,
    Analysis = analysis,
    Procedure = new DynamicSqlStoredProcedureInfo
    {
        ProcedureName = procedure.ProcedureReference.Name.BaseIdentifier.Value,
        SchemaName = procedure.ProcedureReference.Name.SchemaIdentifier?.Value,
        BodyStartOffset = bodyStart,
        BodyLength = bodyEnd - bodyStart,
        // Optional: ExpectedSourceHash = "<SHA-256 hex of originalScript>",
        AnsiNullsOn = true,          // from module/catalog metadata
        QuotedIdentifierOn = true    // from module/catalog metadata
    },
    Options = new DynamicSqlGenerationOptions
    {
        CallerPermissionsVerified = true // only when verified for this deployment
    }
};

DynamicSqlGenerationResult result = new DynamicSqlGenerationPipeline()
    .Generate(request);

if (result.GeneratedSql is not null)
{
    // Status is Succeeded or SucceededWithWarnings.
    // Inspect result.Warnings and result.Diagnostics before deployment.
}
else
{
    // Rejected / RequiresManualReview / Failed: inspect result.Diagnostics,
    // result.Errors, and result.ManualReviewItems.
}
```

## Request Requirements

`DynamicSqlGenerationRequest` requires `OriginalScript`, `Analysis`,
`Procedure`, and `Options` to be non-null.

- **`OriginalScript`** is the canonical complete procedure script text
  (character-for-character). It is parsed with
  `TSql160Parser(initialQuotedIdentifiers: true)` and must contain exactly one
  supported complete stored procedure wrapper: `CREATE PROCEDURE`,
  `CREATE OR ALTER PROCEDURE`, or `ALTER PROCEDURE`. Comments/whitespace in the
  header are preserved. Statements outside the procedure body (for example
  another statement after the procedure, or a second procedure) are rejected;
  a trailing `GO` batch separator in the preserved suffix is allowed.
- **`Analysis`** must be the existing `SqlJoinUsageAnalysisResult` for the same
  script/AST. It is treated as a read-only snapshot: the generator validates it
  but never mutates it, never rebuilds it from the analyzer, and never invents
  missing model data.
- **`Procedure`** carries only metadata not present in the model:
  - `ProcedureName` (base name, without schema) must match the parsed procedure
    header.
  - `SchemaName` is optional; when supplied it must match the parsed header.
    When the procedure is schema-qualified in the script, supply the schema.
  - `BodyStartOffset`/`BodyLength` must identify exactly the complete top-level
    `StatementList` span: from the start of the first top-level body statement
    to the end of the last one. For `AS BEGIN ... END`, the outer
    `BEGIN...END` block is the single statement list entry, so the body slice
    includes `BEGIN` and `END`; the header slice ends before it. For a single
    statement body, the slice is that statement. A contiguous sub-span (partial
    body) requires manual review (`DSG-GATE-019`) and no SQL is emitted.
  - `ExpectedSourceHash` is optional; when present it must match the SHA-256 hex
    hash of `OriginalScript`.
  - `AnsiNullsOn` and `QuotedIdentifierOn` are creation-time module settings
    supplied by the caller from catalog/deployment metadata. Both must be
    supplied and `true` for Mode A; `null` (unknown) or `false` (OFF) requires
    manual review. The generator does not infer them from the script or inject
    `SET` statements into the preserved header.
- **`Options`**:
  - `Mode` defaults to `PreserveSemantics` (Mode A); Mode B and Mode C are not
    implemented and are rejected.
  - `ChunkLargeSqlLiterals` (default `true`): split long generated national
    literals into adjacent `N'...'` constants joined by `+` (maximum 4000
    UTF-16 code units per chunk, backing off one unit at a surrogate-pair
    boundary). The first operand is wrapped as
    `CAST(N'...' AS NVARCHAR(MAX))` so the concatenation expression is
    max-typed and cannot be silently truncated by non-MAX string-concatenation
    rules. Only generator-emitted constant SQL text is joined; runtime values
    are never concatenated.
  - `IncludeSourceMappings` (default `true`): populate `SourceMappings`.
  - `GeneratedVariablePrefix` (default `@__GDS_`): prefix for the generated
    dynamic-SQL variable; collision-checked against all scanned source names.
  - `CallerPermissionsVerified` (default `false`): explicit caller/deployment
    acknowledgement that callers have the permissions required by dynamic SQL.
    Ownership chaining does not apply to dynamic SQL; when the body references
    schema objects or executes procedures, `false` requires manual review. When
    `true` is acknowledged, a `DSG-INFO-001` informational diagnostic is
    recorded.
  - `SelectedOptionalPredicateIds` (default empty): reserved for future Mode B;
    a non-empty list is rejected.

Options may narrow generation but never bypass validation, eligibility, or
safety gates.

## Result, Status, and Eligibility

| Eligibility | Result status | `GeneratedSql` |
| --- | --- | --- |
| `Ready` | `Succeeded` | present |
| `ReadyWithWarnings` | `SucceededWithWarnings` | present |
| `RequiresManualReview` | `RequiresManualReview` | `null` |
| `Rejected` | `Rejected` | `null` |

`Failed` is returned when assembly or output validation fails (or an unexpected
internal error is caught) and always has `GeneratedSql == null`. No partial SQL
is ever returned.

Result invariants:

- `GeneratedSql` is non-null only for `Succeeded` and `SucceededWithWarnings`.
- `Errors` is populated for `Rejected`/`Failed` (blocking non-manual-review
  error messages); `ManualReviewItems` is populated for
  `RequiresManualReview`; `Warnings` is a convenience view of warning messages.
- `Diagnostics` holds all structured diagnostics from all stages.
- `Parameters` holds the declared/bound scalar parameters for a successful
  result (empty otherwise); `SourceMappings` is populated only on success when
  requested.

## Eligibility and Hard Gates (Mode A / Section 8A)

The pipeline fails closed. Hard gates produce blocking manual-review
diagnostics and no SQL:

- Procedure body span invalid, partial, or statements exist outside the single
  body; source/model correspondence or hash mismatch.
- `RETURN` statement anywhere in the body (no automatic RETURN rewrite).
- Module identity/nesting: `@@PROCID`, `@@NESTLEVEL`, `ERROR_PROCEDURE()`,
  `ERROR_LINE()`, and any other module-identity-dependent use.
- Entry-reaching `@@ROWCOUNT` or `@@ERROR` (the wrapper executes statements
  before the dynamic batch, so entry state can change).
- In-body `SET ANSI_NULLS` / `SET QUOTED_IDENTIFIER`, or batch/parse-control SET
  options (`PARSEONLY`, `NOEXEC`, `FMTONLY`, `SHOWPLAN_*`, etc.).
- In-body `EXECUTE AS` / `REVERT`.
- Procedure parameters that are table-valued/`READONLY`, cursor, or non-`sysname`
  user-defined types; unsupported type metadata.
- Referenced variables that are neither procedure parameters nor declared inside
  the body; duplicate or conflicting declarations (including procedure
  parameters and body locals/table variables).
- Non-temporary DDL, administrative, or security statements.
- `MERGE`; unresolved DML metadata (such as unresolved SET-clause columns or
  unresolved targets); `Unsupported`/`Unknown` analysis findings; or
  unrecognized/unclassified constructs.
- Missing, mismatched, or OFF module `ANSI_NULLS` / `QUOTED_IDENTIFIER`
  metadata.
- `CallerPermissionsVerified == false` when the preserved body references
  schema objects or executes procedures.
- Generated variable name allocation cannot be made collision-free.
- Parameter closure/declaration-binding consistency failure.

Unsafe or unverifiable requests are rejected or sent to manual review; they are
never emitted with partial SQL.

### Warnings (Preserved Whole-Body Constructs)

Whole-body preservation allows some constructs to be retained with warnings,
provided all hard gates pass. Examples: preserved scope-sensitive constructs
(`DSG-WARN-001`), partial analysis (`002`), ambiguous analysis (`003`), Other
predicate leaves (`004`), temporary tables (`005`), table variables (`006`),
local cursors (`007`), transactions (`008`), `TRY...CATCH`/`THROW`/`RAISERROR`
(`009`), `GOTO`/labels (`010`), nested `EXEC`/dynamic SQL (`011`, preserved
verbatim and opaque), `USE` (`012`), runtime SET options (`013`), `OUTPUT`
clauses (`014`), INSERT targets/columns not modeled (`015`), header
`EXECUTE AS` (`016`), and function-call SET clauses (`017`). Warnings signal
review items; they are not permission to transform SQL.

## Parameter Transfer

Only procedure parameters actually referenced by the full procedure body AST
are declared and bound; unreferenced parameters are omitted. Transfer rules:

- Full-source AST closure, not model usages alone, determines referenced
  parameters, so usages in `SET`, `IF`/`WHILE`, `EXEC` arguments, `PRINT`,
  `THROW`, cursor `FETCH`, and other statements not modeled by the Analysis
  Model are covered.
- Parameters are emitted in AST declaration order, deterministically. Original
  names, types, length/`MAX`/precision/scale, and `OUTPUT` are preserved.
  Supported scalar types are built-in scalar types (excluding `None`, `Cursor`,
  `Table`, `Vector`), `xml`, and `sysname` user type. TVP/`READONLY`, cursor,
  other user-defined types, and `VARYING`/unsupported metadata are gated.
- Local variables, table variables, and cursors are declared and used only
  inside the preserved batch; they are never scalar-bound across
  `sp_executesql`.
- Nested `EXEC` named-argument targets (for example `@p = @id` where `@p` is
  the callee's parameter name) are not treated as outer variable references,
  but they are still included in the collision-name scan.
- Generated wrapper variable names (the dynamic SQL variable and, when
  parameters are transferred, the parameter-definitions variable) use
  `GeneratedVariablePrefix` and deterministic suffix searches that skip every
  name discovered in the source and each other; exhaustion (beyond 1000
  candidates) requires manual review.
- Parameter definitions are transported through the generated
  `NVARCHAR(MAX)` definitions variable using the same max-typed literal
  expression as the body, not as a `CAST`/concatenation expression directly
  inside `EXECUTE` (which accepts variables/constants, not scalar
  expressions).
- Runtime parameter values are never inspected, serialized, or concatenated.

## Body Preservation and Generated Wrapper

Preserved header and suffix slices are copied byte-for-byte from
`OriginalScript`. The body slice is transported as a max-typed escaped
national literal expression: each `'` becomes `''`, characters are otherwise
unchanged, chunks are at most 4000 UTF-16 code units (backing off at a
surrogate-pair boundary), the first literal is wrapped as
`CAST(N'...' AS NVARCHAR(MAX))`, and additional chunks are adjacent `N'...'`
constants joined by `+`. Casting the first operand makes the entire
left-associative concatenation expression `NVARCHAR(MAX)`, preventing silent
non-MAX concatenation truncation before assignment. Decoding the generated
body literal expression reproduces the original body slice exactly, including
whitespace, comments, line endings, quotes, and statement text.

Generated layout (fixed `\r\n` line endings only inside generated wrapper text;
the definitions declaration/assignment appear only when procedure parameters
are transferred):

```sql
<original header>\r\n
DECLARE @__GDS_Sql NVARCHAR(MAX);\r\n
DECLARE @__GDS_Params NVARCHAR(MAX);\r\n          -- only with parameters
SET @__GDS_Sql = CAST(N'<escaped body>' AS NVARCHAR(MAX))[ + N'<chunk>'];
SET @__GDS_Params = CAST(N'<escaped definitions>' AS NVARCHAR(MAX))[ + N'<chunk>']; -- only with parameters
EXEC sys.sp_executesql @__GDS_Sql[, @__GDS_Params, <bindings>];\r\n
<original suffix>
```

The `sys.sp_executesql` call has no definitions/binding arguments when no
procedure parameters are referenced. Definitions/bindings preserve parameter
names, types, lengths/MAX/precision/scale, and `OUTPUT` (binding form
`@out = @out OUTPUT`). The definitions text itself is moved through the
generated `NVARCHAR(MAX)` variable because `EXECUTE` argument syntax does not
accept `CAST`/concatenation expressions. No SQL text is rewritten, optimized,
reordered, or normalized in the body.

When `IncludeSourceMappings` is enabled, `SourceMappings` contains:

- `PreservedHeader`: original header span to generated header span;
- `GeneratedWrapper`: no original span to the generated wrapper span;
- `PreservedBodyEmbedded`: original body span to the generated body literal
  expression span (including `CAST(N'...' AS NVARCHAR(MAX))`, chunks, and `+`
  syntax);
- `PreservedSuffix`: original suffix span to generated suffix span (only when
  the suffix is non-empty).

## Diagnostics

Every diagnostic has `Code`, `Kind`, `Severity`, `Message`,
`RequiresManualReview`, and optional `SourceOffset`, `ScopeId`, `PredicateId`,
`FragmentId`, `ParameterName`, and `ConstructName`. Stable code families:

- `DSG-INPUT-001..003`: invalid/missing input, invalid procedure metadata/spans,
  source hash mismatch.
- `DSG-MODEL-001..010`: invalid Analysis Model, referential integrity, offsets,
  source parse/correspondence failures, scope/predicate/parameter anchor
  mismatches, parameter metadata mismatch, declaration correspondence.
- `DSG-OPTION-001`: unsupported mode/option/selection.
- `DSG-GATE-001..019`: hard eligibility gates (see above).
- `DSG-WARN-001..017`: preserved-construct and preserved-analysis warnings.
- `DSG-INFO-001`: caller-permission acknowledgement recorded.
- `DSG-FAIL-001..004`: generated script parse failure, structural/wrapper
  failure, embedded inner SQL validation failure, unexpected internal failure.

Exact constants are in `DynamicSqlDiagnosticCodes`.

## Validation Guarantees and Limitations

Before a successful result is returned, the generator verifies:

1. Request/options/types/hash/body bounds, source parse with zero errors, one
   supported procedure wrapper, name/schema match, exact complete body span, and
   no outside statements.
2. Analysis Model integrity and correspondence with the parsed source
   (offsets, scopes, predicates/fragments, joins/DML, parameters/declarations),
   without mutating the model.
3. Full-source AST scope-sensitivity gates and variable/parameter closure,
   including schema-object/permission requirements and generated-name collision
   checks.
4. Output reparse with `TSql160Parser(initialQuotedIdentifiers: true)` and zero
   errors; wrapper shape (three statements without parameters, five with
   parameters) with one direct `sys.sp_executesql`; generated declarations are
   `NVARCHAR(MAX)` and collision-free; body and definitions literal expressions
   are decodable from max-typed `CAST`/national literals only; 1:1
   declaration/binding/plan/AST name/type/`OUTPUT`/order agreement; uniqueness
   of names; preserved header/suffix and body/request span byte equality;
   structure-plan offsets/slices and source mappings match the generated and
   original regions; decoded inner SQL byte-for-byte equality with the original
   body; inner SQL reparse with zero errors; and a fresh inner
   scope-sensitivity/closure scan with no blocking gate.

Phase 1 hardening review (2026-12-20) additionally guaranteed that long
chunked literals cannot be silently truncated (max-typed `CAST` chain),
parameter definitions use a valid `EXECUTE` variable argument, malformed
Analysis Models reject deterministically instead of failing internally,
predicate-parent validation is order-independent, malformed model type text
with trailing SQL is rejected, and output validation independently checks
offsets/slices, mappings, literal max-typing, and plan-vs-AST parameter
metadata. The shared Analysis Model/Analyzer/legacy APIs were not changed; see
Architecture Section 17 for details.

Limitations and unverified behavior:

- Reparse and structural validation are **not semantic proof** and do not prove
  runtime equivalence. No SQL is executed and no database is accessed, so
  SQL Server execution compatibility is not claimed or verified.
- Callers/deployers remain responsible for module `ANSI_NULLS`/
  `QUOTED_IDENTIFIER` catalog facts, caller permissions, ownership-chaining
  implications, deployment settings, and runtime behavior (error handling,
  transactions, compile-time checks, query plans/performance, exit state).
- Case-sensitive collation identifier behavior is not modeled; the scanner uses
  case-insensitive name/closure comparison.
- Nested `EXEC`/dynamic SQL text is preserved verbatim and opaque: the
  generator neither analyzes nor rewrites nested dynamic SQL, and nesting/error
  context can differ.
- Mode B (parameter-dependent query construction) and Mode C (optimization) are
  not implemented; partial-body transformation and `RETURN` lowering are not
  implemented.
- The Analysis Model remains unchanged; constructs it does not model are
  handled by the generator-side full-source AST scan, which can only narrow
  eligibility, never widen it.
