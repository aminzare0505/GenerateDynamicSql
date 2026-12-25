# Analysis Model → Code Generation Contract

Last updated: 2026-12-19

This contract is the readiness baseline for two future consumers:

1. a **Dynamic SQL Generator** (`sp_executesql` / dynamic statement construction), and
2. a **C# Code Generator** (strongly typed C# data-access code).

Neither generator is implemented by this review. This document defines what the
analysis model guarantees, what it does not guarantee, and how future
generators must consume it without changing SQL semantics.

## 1. Purpose, Audience, and Scope

- **Audience:** implementers and reviewers of future Dynamic SQL and C# code
  generators that consume `SqlJoinUsageAnalysisResult`.
- **In scope:** the reusable analysis model produced from a parsed ScriptDom
  `TSqlFragment`: `QueryScopes`, `Joins`, `DataModifications`, `Predicates`,
  `Fragments`, and `Parameters`.
- **Out of scope:** SQL execution, database access, schema introspection,
  rendering, rewriting, parameter binding, and the join-centric
  `SqlJoinReport` (a projection of `Joins`).
- **Source of truth:** the analysis model in `GenerateDynamicSql/Models/Join/`
  and the analyzer/collector code documented in
  `Docs/Ai/JOIN_USAGE_ANALYSIS.md`.

Consumers must treat the returned model as a read-only snapshot. It contains
no back-references to script tokens, parsers, or report entries.

## 2. Entry Points, Model Ownership, and Ordering

### Entry points

```csharp
var parser = new TSql160Parser(initialQuotedIdentifiers: true);
using var reader = new StringReader(sql);
var fragment = parser.Parse(reader, out var errors);

// Full pipeline: analysis + join-centric report.
var pipelineResult = new SqlJoinAnalysisPipeline().Analyze(fragment);

// Analysis model only (preferred for generators).
var analysis = new SqlJoinUsageAnalyzer().Analyze(fragment);
```

- `pipelineResult.Analysis` and `analysis` are
  `SqlJoinUsageAnalysisResult` instances.
- `pipelineResult.Report` is derived one-to-one from `Analysis.Joins`; future
  generators should consume `Analysis`, not `Report`.
- Generators must not reparse SQL to “fill in” metadata the analyzer already
  reports. If required metadata is absent, treat that as a documented gap
  (Section 10) and preserve the original SQL or require manual review.

### Model ownership and ordering

- `SqlJoinUsageAnalysisResult.Joins` contains one `SqlJoinInfo` per collected
  qualified/unqualified JOIN node, in traversal order.
- `DataModifications` contains one `SqlDataModificationInfo` per analyzed
  UPDATE/DELETE statement, including direct `UpdateSpecification` /
  `DeleteSpecification` roots.
- `QueryScopes` contains one `SqlQueryScopeInfo` per registered scope. Scope,
  predicate, and fragment identifiers are unique within one result.
- `Fragments` contains one fragment per predicate node (including logical
  groups and negation nodes). Predicate nodes reference their fragment through
  `SqlPredicateInfo.Fragment`.
- Parent/child scope links are `SqlQueryScopeInfo.ParentScopeId` and
  `ChildScopeIds`; a scope’s `ScopeId` also appears on JOINs, DML metadata,
  predicates, fragments, and parameter usages.
- The analysis model never references `SqlJoinReportEntry`; changing a report
  field must not change analysis semantics.

## 3. Non-Negotiable Safety Invariants

These apply to every generator built on the model:

1. **No implicit removal.** `IsPotentialRemovalCandidate`,
   `IsUnused`-style checks (`!IsUsed`), `CanBecomeOptional`, and
   `CanMakePredicateOptional` are *review signals*, never authorization to delete
   a JOIN, predicate, or fragment.
2. **Preserve three-valued logic.** Do not rewrite predicates in a way that
   changes `TRUE` / `FALSE` / `UNKNOWN` behavior (for example replacing a
   null-rejecting predicate with an equality comparison, or moving a predicate
   across an outer join boundary).
3. **Preserve operator precedence and negation.** Predicate trees record
   AND/OR/NOT structure that must be preserved with parentheses where needed.
   An ancestor `NOT` suppresses optionality and must never be dropped or moved
   into its children.
4. **Parameterize all runtime values.** Literal values and generated dynamic
   values must be bound as parameters (`@p`) for the Dynamic SQL consumer and
   as typed parameters/arguments for the C# consumer. Never concatenate
   untrusted values into SQL text. Parameter *names* are identifiers, not
   values; do not treat metadata text (for example `DefaultValue` or
   `DataType`) as executable SQL.
5. **Preserve DML semantics conservatively.** UPDATE function-call SET clauses
   (for example `column.modify(...)`) are not simple assignments. Preserve
   their original syntax unless a reviewed transformation proves otherwise.
   Table-variable targets are variables, not physical tables.
6. **Fail closed on uncertainty.** If `AnalysisStatus` is `Ambiguous`,
   `PartiallyAnalyzed`, `RequiresManualReview`, `Unsupported`, or `Unknown`, or
   if `HasUnresolvedSetClauseColumns` is true, the generator must preserve the
   original construct unchanged or surface a manual-review requirement. It
   must not guess missing columns, aliases, target kinds, or nested-scope
   attribution.
7. **No SQL execution or database assumptions.** Do not infer schema,
   collation, row counts, or primary keys from the model; the analyzer does not
   record them.

## 4. Analysis Status and Confidence Gate

### Status values (`SqlAnalysisStatus`)

| Value | Meaning for consumers |
| --- | --- |
| `Unknown` | Not resolved. Treat as unsafe to transform; preserve or review. |
| `FullyAnalyzed` | No known partial/ambiguous/manual-review signal. Qualified usage may still be eligible for reviewed generation. |
| `PartiallyAnalyzed` | Analysis is intentionally incomplete (nested subqueries, derived tables, function-call SET clauses, non-named sources, comma/parenthesized joins, table-variable DML targets). Preserve or review; do not optimize away parts. |
| `Ambiguous` | Unqualified or unresolved column references exist; attribution is incomplete. Preserve unqualified references and review. |
| `RequiresManualReview` | MERGE, unrecognized `Other` predicate shapes, or explicit review signals. Do not transform automatically. |
| `Unsupported` | No usable table/scope analysis. Preserve original SQL. |

### Confidence values (`SqlAnalysisConfidence`)

- `High` — fully analyzed with qualified, attributable references.
- `Medium` — partial analysis (nested subqueries, derived sources,
  non-named sources, function-call SET clauses, table-variable targets, etc.).
- `Low` — ambiguity, unsupported analysis, MERGE, or manual-review status.

### Status precedence

Scope status resolves in this order (first match wins):

1. unsupported table reference → `Unsupported`/`Low` when no tables were
   collected, otherwise `PartiallyAnalyzed`/`Low`;
2. unqualified-column ambiguity → `Ambiguous`/`Low`;
3. manual-review signal or `StatementKind == Merge` →
   `RequiresManualReview`/`Low`;
4. partial-analysis signal → `PartiallyAnalyzed`/`Medium`;
5. otherwise `FullyAnalyzed`/`High`.

Consequences for generators:

- A scope can be `Ambiguous` even when the JOIN itself is
  `PartiallyAnalyzed`; check both the JOIN and its scope, and check
  `OuterReferencedAliases` on child scopes.
- A `SqlAnalysisStatus` of `FullyAnalyzed` is a necessary condition for
  automatic transformation, not a sufficient proof that a rewrite is safe.
  Row multiplication/filtering and DML semantics are still recorded in
  `RequiresManualReview` and must be respected.

## 5. Query Scope Contract

Each `SqlQueryScopeInfo` describes one query/DML boundary:

- `ScopeId` — unique identifier; referenced by child scopes, JOINs, DML
  entries, predicates, fragments, and parameter usages.
- `ParentScopeId` / `ChildScopeIds` — direct containment. Root scopes have
  `ParentScopeId == null`. CTE bodies and UNION branches are separate root
  scopes; no synthetic set-operation or CTE scope exists.
- `QueryKind` — `Select`, `Update`, or `Delete` currently. `Insert` and `Merge`
  are reserved values; nested query specifications inside INSERT/MERGE are
  registered as `Select` with the containing `StatementKind` inherited
  (`Insert`/`Merge`).
- `StartOffset` / `FragmentLength` — offsets of the scope’s root specification
  in the analyzed script (`QuerySpecification`, `UpdateSpecification`, or
  `DeleteSpecification`). This span covers the specification, not an enclosing
  statement wrapper, CTE, or UNION. Use fragment offsets/text for local
  rewriting; never use scope offsets to assume exclusive ownership of all text
  between them.
- `Tables` — sources declared in this scope, excluding nested-scope tables.
  Each `SqlScopeTableInfo` carries `TableName`, optional `Alias`,
  `IsDerivedTable`, `SourceKind`, and `TableIdentifiers` (written identifiers
  when available: schema-qualified for named/table-valued-function sources, variable
  name for table variables, alias for derived tables; empty for some `Other`
  sources). A DML target is added if not present in the statement’s own
  `FROM` clause.
- `Aliases` — exposed names collected for this scope (explicit aliases, plus
  base and qualified names for unaliased named tables, plus target exposed
  names for DML).
- `OuterReferencedAliases` — sorted, case-insensitively de-duplicated
  qualifiers **directly referenced in this scope’s own fragments** that match
  any enclosing scope’s exposed aliases and are not shadowed by a local alias.
  This is direct-only semantics:
  - references inside nested query scopes belong to the nested scope, not the
    parent;
  - references are not propagated transitively; a child scope’s outer
    reference does not appear on its ancestors;
  - a scope may record aliases from any enclosing ancestor it directly
    references (not only the immediate parent);
  - local aliases shadow enclosing aliases case-insensitively.
- `AnalysisStatus` / `AnalysisConfidence` — per Section 4.
- `QueryUsesDistinct`, `QueryUsesAggregates`, `QueryUsesTop` — query-shape
  flags. DML scopes set only `QueryUsesTop` from `TopRowFilter`; distinct and
  aggregates are false on the DML scope itself, while nested SELECT scopes
  compute their own flags.

## 6. JOIN and Usage Contract

Each `SqlJoinInfo` represents one `QualifiedJoin`/`UnqualifiedJoin` collected
from a scope’s `FROM` clause:

- **Identity:** `TableName`, `Alias`, `JoinType`, `ScopeId`, `StatementKind`,
  `TableSourceKind`, `TableIdentifiers`.
- **Usage flags:** `IsUsedInSelect`, `IsUsedInWhere`, `IsUsedInOtherJoin`,
  `IsUsedInGroupBy`, `IsUsedInHaving`, `IsUsedInOrderBy`, `IsUsedInSet`.
  - `IsUsed` includes all clause flags plus `IsDmlTarget` (and reserved
    `IsUsedElsewhere`, currently never set).
  - An unqualified `SELECT *` at the root query scope marks root-scope JOINs
    used in SELECT.
  - A JOIN’s **own** `ON` condition does not mark that JOIN used; it is only
    scanned for unqualified-column ambiguity. Other JOINs’ `ON` conditions set
    `IsUsedInOtherJoin`.
- **Ambiguity:** `HasUnqualifiedColumnReferences` flags single-part regular
  column references in analyzed clauses (including the JOIN’s own ON). It does
  not set `IsUsed`; it makes JOIN/scope `Ambiguous` and contributes to
  `RequiresManualReview`.
- **Qualifier rules:** an explicitly aliased JOIN matches only its alias.
  An unaliased named table matches its base name for single-part qualifiers
  and declared identifier suffix for multi-part qualifiers. Comparisons are
  case-insensitive and do not model case-sensitive collations. Nested aliases
  shadow enclosing aliases.
- **DML context:** `IsDmlTarget` marks a JOIN whose table/alias matches the
  containing UPDATE/DELETE target (subject to the alias rules above);
  `DmlTargetTableName`/`DmlTargetAlias` carry the containing DML target
  context, or null for non-DML statements.
- **Removal guidance:**
  - `IsPotentialRemovalCandidate` is exactly `!IsUsed`. It is a review flag.
  - `RequiresManualReview` is true when `!IsUsed` and any of the following:
    UPDATE/DELETE statement, missing ON condition, row multiplication,
    left-row filtering, derived/correlated-derived target, unqualified column
    references, `DISTINCT`, aggregates, or `TOP`.
  - `CanMultiplyRows` currently true for all known JOIN types;
    `CanFilterLeftRows` true for Inner, Right, Cross, and CrossApply. These
    describe row-set risk, not permission to rewrite.
- **Derived tables:** `IsDerivedTable`, `IsCorrelatedDerivedTable`,
  `ReferencedOuterAliases`, and `CorrelationAnalysisPerformed` describe
  derived-table correlation. Correlation metadata does not set `IsUsed`.
- **Report mirror:** `Report.Joins[i]` mirrors `Analysis.Joins[i]`
  one-to-one, including `TableIdentifiers`, usage flags, DML context,
  status/confidence, and derived-table fields. `Report` is not an input to
  generation logic.

## 7. Predicate, Fragment, and Optionality Contract

- Predicate trees cover `WHERE`, `HAVING`, and JOIN `ON` conditions.
  - `SqlPredicateInfo` carries `PredicateId`, `ParentPredicateId`, `ScopeId`,
    `PredicateType`, `LogicalOperator`, `IsNegated`, and `Fragment`.
  - Boolean AND/OR become `LogicalGroup` nodes with
    `And`/`Or`; `NOT` becomes a `LogicalGroup` with `Not` and
    `IsNegated = true`. Parentheses are unwrapped without a node, so
    generators must re-parenthesize based on the tree.
  - Leaf types: `Comparison`, `IsNull`, `Like`, `In`, `Exists`,
    `SubqueryComparison`, `Between`, `FullText`, `Other`. `Other` is
    conservative: its fragment is `RequiresManualReview`/`Low` unless
    unqualified columns take precedence (`Ambiguous`/`Low`).
- Each predicate has one `SqlQueryFragmentInfo`:
  - `FragmentId`, `ScopeId`, `Clause`, `Text`, `StartOffset`,
    `FragmentLength`, `ReferencedColumns` (dotted names), `ReferencedParameters`,
    `HasUnqualifiedColumnReferences`, `CanBecomeOptional`, `AnalysisStatus`,
    `AnalysisConfidence`.
  - `Text` is generated by `Sql160ScriptGenerator` and trimmed; offsets refer
    to the original AST/script. Direct references only: fragment reference
    collection stops at nested query scopes (`ScalarSubquery`,
    `QueryDerivedTable`, `QuerySpecification`, `OPENJSON`). A fragment whose
    direct expression contains a nested scope is `PartiallyAnalyzed`/`Medium`;
    nested dependencies are in the child scope.
  - Status rules: unqualified columns → `Ambiguous`/`Low`; `Other` leaf →
    `RequiresManualReview`/`Low`; nested subquery → `PartiallyAnalyzed`/`Medium`;
    otherwise `FullyAnalyzed`/`High`.
  - `CanBecomeOptional` is true only for an OR logical group with a direct
    non-negated null-check side (`@p IS NULL`) and both sides directly
    referencing the same parameter. `NULL = @p`, `@p = NULL`,
    `@p IS NOT NULL`, and any group under an ancestor `NOT` are excluded.
  - Only the parameter matched by the null-check side receives
    `CanMakePredicateOptional = true`; unrelated parameters in the other side
    are not marked.
- **Generator obligations:** optionality is a candidate signal only. Do not
  remove an optional predicate/fragment without an explicit, reviewed
  transformation; preserve three-valued logic and precedence; treat
  `PartiallyAnalyzed`/`Ambiguous`/`RequiresManualReview` fragments as
  non-rewritable automatically.

## 8. UPDATE, DELETE, and SET Contract

### `SqlDataModificationInfo`

One entry per analyzed UPDATE/DELETE:

- `ScopeId`, `StatementKind` (`Update` or `Delete`).
- `TargetTableName`, `TargetAlias`, `TargetIdentifiers`,
  `TargetSourceKind`, `IsTargetAliasResolved`:
  - Named table target, schema-qualified: `TargetTableName` = base table name;
    `TargetIdentifiers` = identifiers as written; `TargetSourceKind =
    NamedTable`.
  - Named target written as an alias (`UPDATE p ... FROM dbo.Products p`):
    `TargetIdentifiers = ["p"]`, `TargetTableName = "Products"`,
    `TargetAlias = "p"`, `TargetSourceKind = NamedTable`,
    `IsTargetAliasResolved = true`.
  - Table-variable target (`UPDATE @t ...`, `DELETE FROM @t`, `DELETE @t`):
    `TargetTableName = "@t"`, `TargetIdentifiers = ["@t"]`,
    `TargetSourceKind = TableVariable`, `IsTargetAliasResolved = false`,
    `TargetAlias` only when present in the AST.
  - Target kinds outside named/table-variable references are not resolved; the
    DML target fields remain empty/default and the scope is not safely
    transformable.
- `HasFromClause`, `HasWhereClause`, `HasTopClause`, `HasSetClause`.
- `SetClauseColumns` — SET target columns in source order:
  - `AssignmentSetClause` contributes its dotted assignment column;
  - `FunctionCallSetClause` contributes its dotted call-target identifiers
    (for example `p.Notes` for `SET p.Notes.modify(...)`), not the method name.
- `HasFunctionCallSetClauses` — true when any SET clause is a
  `FunctionCallSetClause` (for example XML `.modify()` or other mutators).
  Such clauses are preserved conservatively; they mark the containing scope
  `PartiallyAnalyzed`.
- `HasUnresolvedSetClauseColumns` — true when a function-call SET clause has
  no `MultiPartIdentifierCallTarget` or no identifiers. Its columns are not
  represented; the statement requires manual review/preservation.
- `FromJoinCount` / `HasFromJoins` — JOINs analyzed in the statement’s own
  `FROM` clause only (subquery/derived-table joins are counted in `Joins`, not
  here).

### Analysis behavior on DML

- UPDATE/DELETE scopes register their own `FROM` tables and target exposed
  names; table-variable targets are added to `Tables` if absent and mark the
  scope `PartiallyAnalyzed`.
- UPDATE `AssignmentSetClause.NewValue` expressions and
  `FunctionCallSetClause.MutatorFunction.Parameters` expressions are analyzed
  for JOIN usage (`IsUsedInSet`) and parameter usage (`Clause = Set`).
  Assignment left-hand sides are not analyzed as JOIN usage.
- WHERE predicates are analyzed as usual; DML targets visible to subqueries
  and derived-table correlation include table-variable targets.
- A direct `UpdateSpecification`/`DeleteSpecification` passed to the analyzer
  establishes `Update`/`Delete` statement context for nested query scopes.

### Generator obligations

- Preserve function-call SET clauses verbatim unless explicitly reviewed;
  do not convert them into `column = value` assignments or drop them.
- Preserve table-variable declarations (`DECLARE @t TABLE ...`) and their
  scoping/usage when generating dynamic SQL or C# (table variables are not
  scalar parameters and have no modeled column schema).
- Do not invent missing target columns/tables when `HasUnresolvedSetClauseColumns`
  is true or target metadata is empty.

## 9. Parameter Contract and Value Parameterization

`SqlParameterAnalysisInfo` entries are keyed case-insensitively by `Name`:

- **Declaration metadata:** `Kind` (`ProcedureParameter`, `LocalVariable`,
  `TableVariable`, `ReferenceOnly`), `IsDeclared`, `DataType`,
  `Length`/`IsMaxLength` (`MAX` → `-1`/`true`), `Precision`, `Scale`,
  `DefaultValue`, `IsOutput`, `IsNullable`.
- **Usages:** `SqlParameterUsageInfo` records `ScopeId`, `Clause`,
  `PredicateId`/`FragmentId` for predicate usages, and script
  `StartOffset`/`FragmentLength`.
  - Predicate usages come from WHERE/HAVING/JOIN ON predicate leaves, with
    group fragments contributing distinct parameter names and dependency IDs.
  - Non-predicate usages come from SELECT, SET, GROUP BY, ORDER BY, TOP,
    window clauses, FROM source expressions, UPDATE function-call SET
    arguments, and table-variable DML targets (`Clause = Other` for targets,
    with no predicate/fragment IDs).
- **Dependencies:** `DependentPredicateIds` and `DependentFragmentIds` list
  predicate/fragment nodes that reference the parameter; predicate-fragment
  parameters also appear in `SqlPredicateInfo.Fragment.ReferencedParameters`.
  `CanMakePredicateOptional` is set only for the parameter matched by the
  recognized optional pattern (Section 7).
- **Reference-only names:** parameters/variables referenced without a
  declaration in the analyzed fragment have `IsDeclared = false` and
  `Kind = ReferenceOnly`; they cannot be declared by a generator until an
  external contract supplies type information.

### Consumer obligations

- **Dynamic SQL:** bind every runtime value as a parameter in
  `sp_executesql` or equivalent; never interpolate literal values or metadata
  text (`DefaultValue`, `DataType`, fragment `Text` values) into SQL.
  Keep original parameter names and `OUTPUT` behavior (`IsOutput`).
- **C# generator:** map declared parameters to typed C# members using
  `DataType`/`Length`/`Precision`/`Scale` and nullable/default metadata;
  treat table variables separately from scalar parameters; preserve `OUTPUT`
  direction; do not invent types for `ReferenceOnly` or missing metadata.
- All source-level `Text`/`DefaultValue`/`DataType` strings are untrusted
  metadata for code generation (escape/quote if ever emitted as C#/SQL
  literals; prefer structured metadata over parsing text).

## 10. Consumer Integration Checklist and Documented Gaps

### Required checks before generating code

1. Require nonzero parsed SQL without parse errors; the analyzer does not
   validate syntax.
2. Inspect the root/child `QueryScopes` and their `AnalysisStatus` /
   `AnalysisConfidence`. If any affected scope is not `FullyAnalyzed`, preserve
   or require manual review rather than optimizing.
3. For any JOIN-based transformation, require `RequiresManualReview == false`
   and independently verify semantics; treat `IsPotentialRemovalCandidate` as
   a candidate list only.
4. For predicate/fragment transformations, verify status, optionality, direct
   references, and nested-scope boundaries; never remove fragments or change
   three-valued logic based solely on optionality flags.
5. For UPDATE/DELETE, inspect `SqlDataModificationInfo` including
   `TargetSourceKind`, `TargetIdentifiers`, `SetClauseColumns`,
   `HasFunctionCallSetClauses`, and `HasUnresolvedSetClauseColumns`; preserve
   function-call SET clauses and table-variable targets verbatim when partial.
6. For parameters, verify `IsDeclared`, `Kind`, `IsOutput`, type metadata, and
   usages; parameterize all runtime values.
7. Use the report only as a join-centric presentation; all generator inputs
   come from `Analysis` (or `pipelineResult.Analysis`).

### Implemented and verified capabilities

- Scope tree with parent/child IDs, root offsets, tables (with written
  identifiers), aliases, query-shape flags, status/confidence.
- Direct-only `OuterReferencedAliases` (including direct references to
  grandparent aliases; local alias shadowing; no transitive propagation).
- JOINs for SELECT, INSERT ... SELECT nested queries, UPDATE/DELETE FROM
  clauses, derived tables, APPLY, and nested scopes; `TableIdentifiers`
  mirrored in report entries.
- UPDATE/DELETE metadata including named and resolved-alias targets,
  table-variable targets, assignment SET columns, and function-call SET
  targets/flags; function-call SET arguments participate in JOIN/parameter
  usage; table-variable targets participate in parameter usage.
- Predicate/fragment model with conservative `Other` manual-review status and
  direct fragment references; optional-predicate signal restricted to the
  matched `@p IS NULL` OR pattern.
- Parameter declarations/usages/dependencies with type metadata and
  function-call SET/table-variable target usages.

### Documented gaps (not implemented)

| Gap | Impact / consumer action |
| --- | --- |
| Full MERGE analysis | Nested `USING` queries get `StatementKind = Merge` and `RequiresManualReview`; MERGE target, ON, WHEN actions, and DML metadata are absent. Preserve original MERGE SQL or implement separately. |
| INSERT target/column metadata | INSERT ... SELECT nested query JOINs/predicates are analyzed, but INSERT target/columns are not in `DataModifications`. Preserve INSERT target text; do not derive from the model. |
| `FunctionCallSetClause` mutator semantics | Call-target identifiers and parameter/column usage are recorded conservatively; mutator behavior (e.g., XML method semantics), evaluation order, return types, and expression call targets are not modeled. Preserve exact clause text; scope is `PartiallyAnalyzed`. |
| Table-variable schema | Declaration, target, source, and usages are recorded, but table-variable columns/body schema are not. Preserve declarations and column references verbatim; no schema inference. |
| DML target forms beyond named/table-variable | Other `TableReference` target forms are not resolved into DML target metadata. Preserve original text/manual review. |
| `OUTPUT` clauses | Not analyzed for dependency attribution or targets. Preserve verbatim. |
| Comma joins / parenthesized join groups | Comma joins are not emitted as JOIN entries (multi-item FROM marks scope partial); outer joins over parenthesized join groups are only partially modeled. Review/preserve. |
| Non-named/non-derived table sources | Table variables, TVFs, OPENJSON, PIVOT/UNPIVOT, OPENXML/OPENROWSET/OPENQUERY, CHANGETABLE, OUTPUT table refs, PREDICT, vector/AI sources, etc. are recognized conservatively (`PartiallyAnalyzed`); internal schema/lineage is not modeled. |
| Unqualified/ambiguous columns | Single-part column references are not resolved to tables; scope/JOIN/fragment becomes `Ambiguous`. Preserve or review; consider SELECT aliases in ORDER BY (coarse flag). |
| CTE/UNION lineage | CTE bodies and UNION branches are separate root scopes with no lineage/branch linkage or column mappings. Preserve structure; do not infer lineage. |
| Dynamic SQL strings / static analysis | Dynamic SQL text is opaque. Do not attempt to rewrite or execute it from analysis metadata. |
| Collation-sensitive matching | All comparisons are case-insensitive; case-sensitive collation behavior is not modeled. |
| Aggregate detection coverage | Fixed aggregate-name set (`COUNT`, `SUM`, `AVG`, `MIN`, `MAX`), windowed calls excluded; non-standard aggregates may leave `QueryUsesAggregates` false. |
| Scope offsets scope-only | `StartOffset`/`FragmentLength` describe the root specification span; not the full statement/CTE/UNION wrapper. Use offsets as locators, not ownership of all SQL text. |
| Report vs analysis | `SqlJoinReport` mirrors JOINs only; no report projection for scopes/predicates/fragments/parameters/DML. Generators must consume `Analysis`. |

When implementing either generator, keep this contract and
`Docs/Ai/JOIN_USAGE_ANALYSIS.md` in sync with any model or behavior changes.

## 11. Generator Compatibility Notes (2026-12-20 Hardening Review)

- The Phase 1 Dynamic SQL Generator hardening review made **no changes** to
  `Models/Join/`, `Models/Results/Join/`, `Analysis/Join/`, or `Pipelines/`.
  The shared Analysis Model remains the single reusable contract; the Dynamic
  SQL Generator consumes `SqlJoinUsageAnalysisResult` read-only, adds no
  Dynamic SQL-specific state to shared model instances, and requires no
  Dynamic SQL-only fields from the model. Its full-source AST scope/closure
  scan is generator-side verification only and does not populate or redefine
  shared model semantics.
- **Future C# Code Generator readiness (classification):**
  - *Already supported:* procedure/parameter declarations and scalar type
    metadata (length/`MAX`, precision/scale, default text, `OUTPUT`,
    nullability); query scopes/relationships; tables/aliases/source kinds;
    JOIN usage flags; predicate trees/fragments with referenced columns and
    parameters; DML metadata; analysis status/confidence; source offsets for
    scopes, predicates, fragments, and parameter usages.
  - *Missing but essential before general C# implementation:* result-set /
    column schema metadata (names, types, nullability) for typed result
    mapping; explicit procedure-parameter declaration order/offsets; complete
    parameter usage and statement/control-flow inventory beyond analyzed
    query/DML clauses; `RETURN`/return-value metadata; and TVP
    `READONLY`/table-type and cursor `VARYING`/type-kind flags for signature
    mapping (currently fail-closed in the Dynamic SQL path).
  - *Missing but safely postponable for an initial fail-closed C# generator:*
    full MERGE/INSERT target/column and `OUTPUT`-clause modeling, CTE/UNION
    lineage, main-model temporary-table/transaction/cursor/error inventories,
    module `ANSI_NULLS`/`QUOTED_IDENTIFIER` metadata, and collation details.
  - *Generator-specific (must not be added to the shared model):* C#
    type/nullability mapping, class/method/ADO.NET/formatting concerns; and
    Dynamic SQL wrapper/literal/`sp_executesql` binding mechanics or
    Dynamic SQL-specific eligibility, options, diagnostics, and result models.
- No C# generation implementation, shared generation framework, or analyzer
  contract change was introduced by the hardening review.
