# JOIN Usage Analysis — Technical Documentation

Last updated: 2026-12-18

## Purpose and Scope

JOIN Usage Analysis inspects a ScriptDom `TSqlFragment` and produces a reusable
in-memory analysis model plus a JOIN-centric report. It records:

- JOIN usage per clause for SELECT, INSERT ... SELECT, UPDATE, DELETE, and
  nested query specifications;
- UPDATE/DELETE target metadata and SET right-hand-side dependencies;
- query and data-modification scopes, nested scope relationships, tables,
  aliases, and outer-scope references;
- predicate trees, reusable predicate/fragment metadata, and conservative
  optional-predicate candidates;
- parameters and variables, their declaration metadata, usages, and predicate
  dependencies;
- analysis status and confidence for scopes, JOINs, and predicate fragments.

The analyzer is **analysis-only**: it never removes or rewrites JOINs,
predicates, or SQL fragments, never executes SQL, and never accesses a
database. The analysis model does not depend on `SqlJoinReportEntry`; reports
are built from the analysis result.

Related source files:

- `GenerateDynamicSql/Analysis/Join/SqlJoinUsageAnalyzer.cs`
- `GenerateDynamicSql/Analysis/Join/SqlAnalysisModelCollector.cs`
- `GenerateDynamicSql/Analysis/Join/SqlPredicateAnalyzer.cs`
- `GenerateDynamicSql/Analysis/Join/SqlScopeStructureVisitor.cs`
- `GenerateDynamicSql/Analysis/Join/SqlTableAliasCollectorVisitor.cs`
- `GenerateDynamicSql/Analysis/Join/SqlDerivedTableDependencyAnalyzer.cs`
- `GenerateDynamicSql/Models/Join/SqlAnalysisStatus.cs`
- `GenerateDynamicSql/Models/Join/SqlAnalysisConfidence.cs`
- `GenerateDynamicSql/Models/Join/SqlAnalysisClause.cs`
- `GenerateDynamicSql/Models/Join/SqlLogicalOperator.cs`
- `GenerateDynamicSql/Models/Join/SqlPredicateType.cs`
- `GenerateDynamicSql/Models/Join/SqlTableSourceKind.cs`
- `GenerateDynamicSql/Models/Join/SqlQueryScopeKind.cs`
- `GenerateDynamicSql/Models/Join/SqlParameterKind.cs`
- `GenerateDynamicSql/Models/Join/SqlQueryScopeInfo.cs`
- `GenerateDynamicSql/Models/Join/SqlScopeTableInfo.cs`
- `GenerateDynamicSql/Models/Join/SqlPredicateInfo.cs`
- `GenerateDynamicSql/Models/Join/SqlQueryFragmentInfo.cs`
- `GenerateDynamicSql/Models/Join/SqlParameterUsageInfo.cs`
- `GenerateDynamicSql/Models/Join/SqlParameterAnalysisInfo.cs`
- `GenerateDynamicSql/Models/Join/SqlJoinInfo.cs`
- `GenerateDynamicSql/Models/Join/SqlJoinReportEntry.cs`
- `GenerateDynamicSql/Models/Join/SqlJoinReport.cs`
- `GenerateDynamicSql/Models/Join/SqlStatementKind.cs`
- `GenerateDynamicSql/Models/Join/SqlDataModificationInfo.cs`
- `GenerateDynamicSql/Models/Join/SqlDerivedTableDependencyInfo.cs`
- `GenerateDynamicSql/Models/Results/Join/SqlJoinUsageAnalysisResult.cs`
- `GenerateDynamicSql/Models/Results/Join/SqlJoinAnalysisPipelineResult.cs`
- `GenerateDynamicSql/Builders/SqlJoinReportBuilder.cs`
- `GenerateDynamicSql/Pipelines/SqlJoinAnalysisPipeline.cs`

## Architecture and Data Flow

1. `SqlJoinAnalysisPipeline.Analyze(TSqlFragment)` calls
   `SqlJoinUsageAnalyzer.Analyze(fragment)` and then
   `SqlJoinReportBuilder.Build(analysis)`.
2. `SqlJoinUsageAnalyzer` runs the private `JoinQueryVisitor` over the AST.
   The visitor tracks the containing statement kind with a stack
   (`SELECT`, `INSERT`, `UPDATE`, `DELETE`, or `MERGE`) so nested query
   specifications inherit the containing statement context.
3. The visitor collects declarations (`ProcedureParameter`,
   `DeclareVariableElement`, `DeclareTableVariableStatement`) into
   `SqlAnalysisModelCollector`.
4. Each visited `QuerySpecification`, `UpdateSpecification`, or
   `DeleteSpecification` is registered as a query/DML scope. Its `FROM` tables
   and aliases are collected with scope-local visitors that stop at nested
   query scopes. The scope is registered with its parent scope, tables,
   aliases, query-shape flags, and status seed information.
5. For each analyzed `FROM` clause, `JoinCollectorVisitor` collects
   `QualifiedJoin` and `UnqualifiedJoin` nodes once for the scope and reuses
   the list for JOIN analysis and predicate analysis. It does not descend into
   derived-table queries or nested `QuerySpecification` nodes; those are
   analyzed as child scopes by the outer traversal.
6. For each collected JOIN, the analyzer resolves the joined source
   (`NamedTableReference`, `QueryDerivedTable`, table variables, table-valued
   functions, `OPENJSON`, `PIVOT`/`UNPIVOT`, and other recognized table-source
   kinds), records `TableSourceKind`, checks DML target matching, runs derived
   table correlation analysis, and computes clause usage with
   `ColumnUsageVisitor`.
7. `ColumnUsageVisitor` traverses `SELECT` (SELECT only), `WHERE`,
   `GROUP BY` (SELECT only), `HAVING` (SELECT only), `ORDER BY` (SELECT only),
   UPDATE `SET` right-hand sides, and the `ON` conditions of *other* JOINs,
   recording clause-specific usage flags on `SqlJoinInfo`.
8. `SqlPredicateAnalyzer` converts WHERE, HAVING, and JOIN ON conditions into
   predicate trees and reusable fragments, recording referenced columns,
   parameters, unqualified-column ambiguity, subquery indicators, status, and
   optional-predicate candidates. `ParameterUsageCollectorVisitor` records
   parameter/variable usages in non-predicate clauses (SELECT, SET, GROUP BY,
   ORDER BY, TOP, window, FROM source expressions, etc.) without descending
   into nested query scopes.
9. `SqlAnalysisModelCollector` resolves final scope status/confidence, builds
   parameter entries (declarations merged with usages and predicate/fragment
   dependencies), and holds predicates and fragments.
10. `SqlJoinUsageAnalysisResult` exposes `Joins`, `DataModifications`,
    `QueryScopes`, `Predicates`, `Fragments`, and `Parameters`.
    `SqlJoinReportBuilder` maps every `SqlJoinInfo` to a
    `SqlJoinReportEntry` in the same order (one-to-one) and never feeds data
    back into the analysis model.

## Reusable Analysis Model

The analysis model is designed so future Dynamic SQL and C# code generators
can consume it without reparsing the AST or depending on report models:

- **Scopes** (`SqlQueryScopeInfo`) describe query/DML boundaries, parent/child
  relationships, tables, exposed aliases, outer references, query shape, and
  status/confidence.
- **Predicates** (`SqlPredicateInfo`) describe a tree of logical groups
  (AND/OR/NOT) and leaf predicates, each linked to a **fragment**
  (`SqlQueryFragmentInfo`) containing SQL text, offsets, referenced columns,
  referenced parameters, optionality signal, and status/confidence.
- **Parameters** (`SqlParameterAnalysisInfo`) merge procedure parameter and
  local/table variable declarations with usage locations and dependent
  predicate/fragment identifiers, plus the optional-predicate signal.
- **JOINs** (`SqlJoinInfo`) carry usage flags, scope association, source kind,
  DML target context, derived-table correlation, and status/confidence.
- **Data modifications** (`SqlDataModificationInfo`) carry UPDATE/DELETE
  target and SET metadata, including the `ScopeId`.

`SqlAnalysisStatus` values are `Unknown`, `FullyAnalyzed`,
`PartiallyAnalyzed`, `Ambiguous`, `RequiresManualReview`, and `Unsupported`.
`SqlAnalysisConfidence` values are `High`, `Medium`, and `Low`.

## Query Scope Management

- A scope is registered for each `QuerySpecification` (`Select`), direct
  `UpdateSpecification`/`DeleteSpecification` (`Update`/`Delete`), and each
  nested query specification discovered while traversing. `SqlQueryScopeKind`
  also defines `Insert` and `Merge` for future/explicit scope representation;
  `QueryScopes` currently registers `Select`, `Update`, and `Delete` scopes
  (nested query specifications inside INSERT/MERGE still register as `Select`
  with the inherited `StatementKind`).
- When a nested query scope is registered while another scope is active, its
  `ParentScopeId` points to the enclosing scope and the parent's
  `ChildScopeIds` includes the child. CTE bodies and UNION branches are
  analyzed as separate root scopes with no synthetic parent.
- Scope-local tables are collected by `ScopeTableCollectorVisitor` without
  descending into nested query scopes. Each `SqlScopeTableInfo` records
  `TableName`, optional `Alias`, `IsDerivedTable`, and `SourceKind`.
- `Aliases` contains the exposed names collected for that scope (explicit
  aliases, and base and schema-qualified names for unaliased named tables).
- `OuterReferencedAliases` contains qualifiers referenced by column references
  in the scope that are not local aliases but match enclosing scope aliases.
  `ScopeOuterReferenceVisitor` stops at nested query scopes.
- `QueryUsesDistinct`, `QueryUsesAggregates`, and `QueryUsesTop` describe the
  scope's query shape. DML scopes populate `QueryUsesTop` from `TopRowFilter`;
  distinct/aggregates are false for DML scopes.
- Scope status resolution order (`SqlAnalysisModelCollector`):
  1. unsupported table reference: `Unsupported`/`Low` when no tables were
     collected, otherwise `PartiallyAnalyzed`/`Low`;
  2. unqualified/ambiguous references: `Ambiguous`/`Low`;
  3. manual-review requirement or `StatementKind = Merge`:
     `RequiresManualReview`/`Low`;
  4. nested/partial constructs: `PartiallyAnalyzed`/`Medium`;
  5. otherwise `FullyAnalyzed`/`High`.
- Scope status receives signals from predicate fragments, JOIN analysis status,
  comma/multiple direct FROM items, unsupported table references, non-named/
  non-derived table sources, and unqualified references detected for JOINs.

## Alias Resolution and Table Source Kinds

- `JoinQueryVisitor` maintains a stack of alias sets, one per enclosing query
  or data-modification scope. The aliases visible to a query are the union of
  the current scope's local aliases and all enclosing scopes.
- For UPDATE/DELETE scopes, local aliases include the `FROM` aliases and the
  target table's exposed names (its alias, or its base name and fully qualified
  name when unaliased). This allows correlated subqueries in `WHERE` and `SET`
  right-hand sides to resolve references to the target and joined tables.
- `ColumnUsageVisitor` maintains its own stack of nested query alias sets.
  A reference is rejected as a target for the root JOIN if any active nested
  scope defines the same qualifier (shadowing). This preserves multi-level
  shadowing: an inner alias with the same name as an outer JOIN alias does not
  attribute columns to the outer JOIN.
- For UPDATE/DELETE targets, a single-part target written as an alias is
  resolved to the matching named table alias in the `FROM` clause when one
  exists. The resolved base table name and alias are stored in
  `SqlDataModificationInfo` and on each JOIN's DML target fields. DML target
  matching uses the alias when an alias is present; otherwise it compares
  target table identifiers/exposed names.
- `SqlTableAliasCollectorVisitor` and `ScopeTableCollectorVisitor` recognize:
  - `NamedTableReference` (`SqlTableSourceKind.NamedTable`);
  - `QueryDerivedTable` / `InlineDerivedTable` (`DerivedTable`);
  - `VariableTableReference` (`TableVariable`);
  - `SchemaObjectFunctionTableReference`,
    `VariableMethodCallTableReference`, `BuiltInFunctionTableReference`,
    `GlobalFunctionTableReference`, `FullTextTableReference`,
    `SemanticTableReference` (`TableValuedFunction`);
  - `OpenJsonTableReference` (`OpenJson`);
  - `PivotedTableReference` (`Pivot`) and `UnpivotedTableReference`
    (`Unpivot`), including recording their underlying source table in the same
    scope;
  - `OpenXmlTableReference`, `OpenRowsetTableReference`,
    `OpenQueryTableReference`, `AdHocTableReference`, `BulkOpenRowset`,
    `InternalOpenRowset`, `OpenRowsetCosmos`,
    `ChangeTableChangesTableReference`, `ChangeTableVersionTableReference`,
    `DataModificationTableReference`, `PredictTableReference`,
    `VectorSearchTableReference`, `AIGenerateChunksTableReference`, and
    `AIGenerateFixedChunksTableReference` (`Other`);
  - `JoinParenthesisTableReference` and `OdbcQualifiedJoinTableReference`
    (traversed as part of the same scope).
- ScriptDom verified behavior: `ExplicitVisit(BaseType)` overrides are not
  called for concrete derived node types, so each concrete table-reference
  type is handled explicitly.
- Comparisons are case-insensitive (`StringComparer.OrdinalIgnoreCase`),
  independent of database collation.

## Schema-Qualified Name Matching

`ColumnUsageVisitor.IsMatchingTable` applies these rules to the qualifier
identifiers (all column identifiers except the final column name):

1. If the JOIN target has an explicit alias, **only** that alias matches. The
   base table name and schema-qualified table name are not matched.
2. If the table is unaliased and the qualifier is a single identifier, it
   matches the base table name.
3. If the table is unaliased and the qualifier has multiple parts, it must
   match the corresponding suffix of the declared table identifiers (for
   example `archive.Categories` matches declared `archive.Categories` but not
   `dbo.Categories`).

Visibility is then checked against the root query's collected exposed names and
nested shadowing scopes.

## Column Dependency Analysis

`ColumnUsageVisitor` sets one or more clause flags on `SqlJoinInfo`:

| Flag | Meaning |
| --- | --- |
| `IsUsedInSelect` | Qualifier referenced in SELECT list expressions (including scalar subqueries in the SELECT list), or unqualified `SELECT *` at the root query scope. |
| `IsUsedInWhere` | Qualifier referenced in WHERE (SELECT, UPDATE, or DELETE). |
| `IsUsedInOtherJoin` | Qualifier referenced in another JOIN's ON condition. |
| `IsUsedInGroupBy` | Qualifier referenced in GROUP BY. |
| `IsUsedInHaving` | Qualifier referenced in HAVING. |
| `IsUsedInOrderBy` | Qualifier referenced in ORDER BY. |
| `IsUsedInSet` | Qualifier referenced in an UPDATE SET right-hand side expression. |
| `IsUsedElsewhere` | Reserved; currently never populated. |

Additional JOIN metadata:

- `StatementKind` identifies the containing statement (`Select`, `Insert`,
  `Update`, `Delete`, `Merge`).
- `ScopeId` identifies the containing query scope.
- `TableSourceKind` identifies the joined source kind.
- `IsDmlTarget` is true when the JOIN's table/alias matches the UPDATE or
  DELETE target.
- `DmlTargetTableName` and `DmlTargetAlias` carry the containing DML target
  context for UPDATE/DELETE JOINs.
- `HasUnqualifiedColumnReferences` is true when the analyzed clauses contain a
  single-part regular column reference that cannot be attributed by qualifier.
  It is an ambiguity signal; it does not mark the JOIN as used, but it
  contributes to `RequiresManualReview`.
- `AnalysisStatus` / `AnalysisConfidence` for a JOIN resolve as: unqualified own
  references → `Ambiguous`/`Low`; MERGE statement → `RequiresManualReview`/`Low`;
  non-named/non-derived source kind → `PartiallyAnalyzed`/`Medium`; derived
  table → `PartiallyAnalyzed`/`Medium`; otherwise `FullyAnalyzed`/`High`.

`IsUsed` includes `IsUsedInSelect`, `IsUsedInWhere`, `IsUsedInOtherJoin`,
`IsUsedInGroupBy`, `IsUsedInHaving`, `IsUsedInOrderBy`, `IsUsedInSet`,
`IsDmlTarget`, and `IsUsedElsewhere`. A qualified reference requires at least
two identifier parts. Unqualified column references (`Column`) are not resolved
to a table; they set `HasUnqualifiedColumnReferences` instead. Wildcards such
as `COUNT(*)` are not treated as unqualified column references. Unqualified
`SELECT *` at the root query scope marks every JOIN as used in SELECT.

### JOIN Conditions

- A JOIN's **own** `ON` condition is deliberately not analyzed as usage of
  that JOIN. This avoids marking every JOIN as used merely because its own
  condition references its table. Own-ON references are still scanned for
  unqualified-column ambiguity, which marks the JOIN and scope ambiguous.
- References in the `ON` conditions of **other** JOINs are analyzed and set
  `IsUsedInOtherJoin`.
- Unqualified joins (`CROSS JOIN`, `CROSS APPLY`, `OUTER APPLY`) have no `ON`
  condition, so `HasJoinCondition` is false.

## Predicate and Fragment Analysis

- WHERE, HAVING, and JOIN ON conditions are converted into predicate trees by
  `SqlPredicateAnalyzer`. Each node is a `SqlPredicateInfo` with
  `PredicateId`, `ParentPredicateId`, `ScopeId`, `PredicateType`,
  `LogicalOperator`, `IsNegated`, and a `SqlQueryFragmentInfo`.
- Boolean AND/OR binary expressions become `LogicalGroup` nodes with
  `LogicalOperator.And`/`Or`; `NOT` becomes a `LogicalGroup` with
  `LogicalOperator.Not` and `IsNegated = true`; parentheses are unwrapped
  without adding a node.
- Leaf predicate types are `Comparison`, `IsNull`, `Like`, `In`, `Exists`,
  `SubqueryComparison`, `Between`, `FullText`, or `Other`.
- Each fragment records SQL text (generated from the AST via
  `Sql160ScriptGenerator`), `StartOffset`, `FragmentLength`, referenced columns
  (dotted names), referenced parameters, unqualified-column ambiguity, and
  `CanBecomeOptional`. Fragments have unique `FragmentId` values and are listed
  in `SqlJoinUsageAnalysisResult.Fragments`; predicate nodes point to them.
- Fragment reference collection does not descend into nested query scopes
  (`ScalarSubquery`, `QueryDerivedTable`, `QuerySpecification`, `OPENJSON`).
  A fragment containing a nested subquery is marked `PartiallyAnalyzed`/`Medium`
  because nested dependency attribution lives in the child scope; its own
  `ReferencedColumns`/`ReferencedParameters` reflect direct references only.
- Fragment status: unqualified column references → `Ambiguous`/`Low`; nested
  subquery present → `PartiallyAnalyzed`/`Medium`; otherwise
  `FullyAnalyzed`/`High`.
- **Optional predicate signal**: a `LogicalGroup` OR fragment is
  `CanBecomeOptional` when one side is a direct non-negated parameter null
  check (`@p IS NULL`) and both sides directly reference the same `@p`
  (nested scopes ignored). Under SQL Server three-valued logic,
  `NULL = @p` and `@p = NULL` evaluate to `UNKNOWN` and are not parameter
  null checks; `@p IS NOT NULL` is also excluded. Only the parameter matched
  by the `@p IS NULL` side receives `CanMakePredicateOptional = true`;
  unrelated parameters referenced by the other side are not marked. An
  ancestor `NOT` suppresses the signal for every group beneath it (for
  example, inside `NOT (@p IS NULL OR ...)`). This is a candidate signal
  only; no predicate or fragment is removed.
- Scope status picks up unqualified ambiguity, unsupported, partial, and
  manual-review signals from predicate fragments.

## Parameter Analysis

`SqlJoinUsageAnalysisResult.Parameters` contains `SqlParameterAnalysisInfo`
entries keyed case-insensitively by name:

- **Declarations**:
  - `ProcedureParameter` → `Kind = ProcedureParameter`, including type,
    default value text, explicit nullability, and `IsOutput` for `OUTPUT`;
  - `DeclareVariableElement` → `Kind = LocalVariable`, including type and
    default value;
  - `DeclareTableVariableStatement` → `Kind = TableVariable`,
    `DataType = "TABLE"`;
  - names referenced without a declaration in the analyzed fragment →
    `Kind = ReferenceOnly`, `IsDeclared = false`.
- **Type metadata**: `Length` (with `IsMaxLength = true` and `Length = -1` for
  `MAX`), `Precision`, and `Scale` are extracted from parameterized types
  (`decimal`/`numeric`/`dec` precision/scale; float/datetime2/datetimeoffset/
  time precision; length types length/MAX).
- **Usages**: `SqlParameterUsageInfo` records `ScopeId` (when available),
  `Clause`, `PredicateId`/`FragmentId` for predicate usages, and script
  `StartOffset`/`FragmentLength`. Predicate usages are collected for WHERE,
  HAVING, and JOIN ON predicate leaves; predicate group fragments contribute
  distinct parameter names and predicate/fragment dependencies. Non-predicate
  usages are collected from SELECT, SET, GROUP BY, ORDER BY, TOP, window
  clauses, and FROM table source expressions (function/OPENJSON arguments),
  stopping at nested query scopes.
- **Dependencies**: `DependentPredicateIds` and `DependentFragmentIds` list
  predicate nodes/fragments that reference the parameter, including logical
  groups. `CanMakePredicateOptional` is set only for the specific parameter
  matched by the recognized optional predicate pattern (not for every
  parameter referenced by the OR group, and not under an ancestor `NOT`).

## UPDATE and DELETE Analysis

`UpdateSpecification` and `DeleteSpecification` (both from
`UpdateDeleteSpecificationBase`) are analyzed as follows:

- A scope kind of `Update` or `Delete` is registered with the statement's own
  `FROM` tables/aliases and target exposed names.
- The statement's own `FROM` clause joins are collected and analyzed using the
  same JOIN and column usage visitor as SELECT.
- The `WHERE` clause is analyzed for all JOINs and contributes predicates.
- For UPDATE, each `AssignmentSetClause.NewValue` (SET right-hand side) is
  analyzed and sets `IsUsedInSet` when it references the JOIN. The assignment
  target column on the left-hand side is not analyzed as JOIN usage; SET
  columns are recorded separately in `SqlDataModificationInfo.SetClauseColumns`.
- References in another JOIN's `ON` condition set `IsUsedInOtherJoin`.
- The containing statement kind is set to `Update` or `Delete` on every JOIN in
  the statement, including joins in nested subqueries and derived tables.
- A JOIN that is the DML target gets `IsDmlTarget = true` and is considered
  used via `IsUsed`.
- A `SqlDataModificationInfo` entry is recorded for every UPDATE/DELETE
  statement (including direct `UpdateSpecification`/`DeleteSpecification`
  fragments analyzed standalone) with:
  - `ScopeId`, `StatementKind`
  - `TargetTableName`, `TargetAlias`, `TargetIdentifiers`
  - `IsTargetAliasResolved`
  - `HasFromClause`, `HasWhereClause`, `HasTopClause`, `HasSetClause`
  - `SetClauseColumns`
  - `FromJoinCount` (only JOINs in the statement's own `FROM` clause).
- `QueryUsesTop` is populated for DML from `TopRowFilter`.

For example:

```sql
UPDATE p
SET p.Price = c.PriceMultiplier * p.Price
FROM dbo.Products p
INNER JOIN dbo.Categories c ON c.Id = p.CategoryId
WHERE p.IsActive = 1;
```

produces one JOIN for `Categories`/`c` with `StatementKind = Update`,
`ScopeId` pointing to the UPDATE scope, `IsUsedInSet = true`, `IsUsed = true`,
and `DataModifications` containing target `Products` alias `p` with SET column
`p.Price`.

Additional unqualified columns such as `WHERE IsActive = 1` set
`HasUnqualifiedColumnReferences = true` on the JOIN and mark the scope
`Ambiguous`, signaling that the analysis is incomplete for that scope.

## Derived Tables and Correlation

When the joined source is `QueryDerivedTable`:

- `IsDerivedTable` is `true`, `TableSourceKind = DerivedTable`.
- `CorrelationAnalysisPerformed` is `true` when the derived table has an alias
  (valid T-SQL derived tables require an alias).
- `SqlDerivedTableDependencyAnalyzer` visits the derived query and records
  qualifiers that resolve to aliases from the outer/current visible alias sets
  and are not defined in nested local scopes.
- `IsCorrelatedDerivedTable` is true when at least one such outer alias is
  referenced, and `ReferencedOuterAliases` contains the sorted referenced names.
- The derived query itself is analyzed as a child query scope.
- In UPDATE/DELETE scopes, the visible outer aliases include the DML target
  exposed names and `FROM` aliases, so references from a derived table to the
  DML target are detected as correlation.
- Correlation inspection derives the qualifier from the second-to-last
  identifier part, so alias/base-name correlation matching is less complete
  than column usage matching for schema-qualified names.
- Correlation metadata does not automatically set `IsUsed`; derived-table
  flags contribute to `RequiresManualReview`.

## Usage, Removal Candidate, and Manual Review Meanings

- `IsUsed`: at least one usage flag is true.
- `IsPotentialRemovalCandidate`: defined as `!IsUsed`. This is a **candidate
  signal only** and does not guarantee that removing the JOIN preserves results.
- `RequiresManualReview`: conservative guard for unused JOINs. It is true when
  `!IsUsed` and any of the following hold:
  - the containing statement is UPDATE or DELETE;
  - the JOIN has no ON condition;
  - the JOIN can multiply rows;
  - the JOIN can filter left rows;
  - the target is a derived table or correlated derived table;
  - the analyzed clauses contain unqualified column references
    (`HasUnqualifiedColumnReferences`);
  - the query uses `DISTINCT`, aggregates, or `TOP`.

`CanMultiplyRows` is true for all currently known JOIN types. `CanFilterLeftRows`
is true for Inner, Right, Cross, and CrossApply. `QueryUsesAggregates` uses
`AggregateFunctionDetectorVisitor` over the scope's `QuerySpecification`,
looking for a fixed aggregate-name set (`COUNT`, `SUM`, `AVG`, `MIN`, `MAX`),
ignoring windowed calls (`OVER (...)`) and not descending into nested query
scopes; this covers aggregates anywhere in the scope's SELECT/GROUP BY/HAVING/
ORDER BY expressions.

## Analysis and Report Consistency

`SqlJoinReportBuilder` copies every field from `SqlJoinInfo` to
`SqlJoinReportEntry` one-to-one, including table name, alias, JOIN type, all
usage flags, statement/DML metadata, `ScopeId`, `TableSourceKind`,
`AnalysisStatus`, `AnalysisConfidence`, ambiguity metadata, row/filter/
query-shape flags, and derived-table/correlation data. Computed properties
(`IsUsed`, `IsPotentialRemovalCandidate`, `RequiresManualReview`) use identical
formulas on both models. Therefore `Analysis.Joins.Count == Report.JoinCount`,
and per-JOIN data matches between the two outputs.
`SqlJoinReport.PotentialRemovalCandidates` and
`SqlJoinUsageAnalysisResult.PotentiallyUnusedJoins` select the same `!IsUsed`
set.

`SqlJoinUsageAnalysisResult.QueryScopes`, `Predicates`, `Fragments`,
`Parameters`, and `DataModifications` are the reusable analysis model and are
intentionally not mirrored in the join-centric report; future generators should
consume `Analysis` or the pipeline's `Analysis` property.

## Supported and Unsupported SQL Constructs

| Construct | Parsed / Structure Recognized | Analysis Behavior |
| --- | --- | --- |
| SELECT | Yes | Scope, aliases, table sources, JOINs, predicates, parameters, and clause usage analyzed. Qualified references are fully analyzed; unqualified references are flagged Ambiguous. |
| INSERT ... SELECT | Yes | Insert statement sets `StatementKind = Insert`; nested SELECT registers a `Select` scope with `StatementKind = Insert`; JOINs/WHERE/predicates analyzed. INSERT target/columns are not recorded in `DataModifications`. |
| UPDATE ... FROM | Yes | `Update` scope, target resolution, FROM JOINs, WHERE, SET RHS dependencies, predicates, parameters, and `SqlDataModificationInfo`. |
| DELETE ... FROM | Yes | `Delete` scope, target resolution, FROM JOINs, WHERE, predicates, parameters, and `SqlDataModificationInfo`. |
| MERGE | Parse/AST only | Not fully implemented. Nested query specifications (for example in `USING`) are analyzed as `Select` scopes with `StatementKind = Merge`; scopes/JOINs are marked `RequiresManualReview`/`Low`. MERGE target, ON, WHEN actions, and DML info are not modeled. |
| UNION / UNION ALL | Yes | Each branch `QuerySpecification` is analyzed as its own root scope; no synthetic set-operation scope or branch linkage is created. |
| CTE | Yes | Each CTE query specification is analyzed as its own root scope; CTE references are treated as named tables. Column mappings/lineage are not resolved. |
| Recursive CTE | Yes | Same as CTE; recursive self-references are analyzed as named table sources without lineage resolution. |
| CROSS APPLY / OUTER APPLY | Yes | Detected as JOINs (`CrossApply`/`OuterApply`); table-valued sources are `TableValuedFunction` and marked partial; usage and correlation tracked. |
| Derived Tables | Yes | JOIN target recognized, correlation analyzed, and inner query analyzed as child scope. |
| Correlated Subqueries | Yes | Child scopes with parent linkage, outer alias references computed, alias shadowing isolated; enclosing predicate fragments marked partial and status propagated. |
| EXISTS / NOT EXISTS | Yes | `Exists` predicate (with `LogicalGroup`/`Not` for NOT EXISTS); subquery is a child scope. |
| Window Functions | Yes (usage) | SELECT/window column references count as SELECT usage. Windowed aggregate calls are excluded from `QueryUsesAggregates`. Window semantics/lineage are not modeled. |
| GROUP BY / HAVING | Yes | Usage flags `IsUsedInGroupBy`/`IsUsedInHaving`; HAVING predicates analyzed; aggregates detected. |
| DISTINCT / TOP | Yes | `QueryUsesDistinct`/`QueryUsesTop` on JOIN and scope; contributes to manual review. TOP parameter usages collected. |
| Table Variables | Yes | Source kind `TableVariable`, aliases exposed, declarations recorded as `SqlParameterKind.TableVariable`; joins recognized and marked partial. Table-variable body columns are not modeled. |
| Table-Valued Functions | Yes | Source kind `TableValuedFunction` (schema/global/built-in/method), aliases exposed, joins recognized and marked partial; arguments participate in parameter usage collection. |
| OPENJSON | Yes | Source kind `OpenJson`, alias exposed, joins recognized and marked partial; source expressions participate in parameter usage collection. |
| PIVOT / UNPIVOT | Yes (source) | Source kinds `Pivot`/`Unpivot`, aliases exposed, underlying source recorded in scope; joins against pivot/unpivot aliases recognized and partial. Pivot output lineage is not modeled. |
| Comma joins | Parsed | Not emitted as `SqlJoinInfo`; direct FROM has multiple items → scope marked `PartiallyAnalyzed`. |
| Parenthesized joins | Parsed | Inner qualified joins are collected; an outer join whose right side is a parenthesized join group is not emitted as a JOIN entry; scope marked partial. |
| OUTPUT clauses | Parsed | Not analyzed for dependency attribution (`OUTPUT`/`OUTPUT INTO` columns and targets are not modeled). |

## Performance Notes

- FROM aliases, table source tables, query-shape flags, aggregate detection,
  and JOIN collection are computed once per scope, not once per JOIN.
- Scope table/alias/outer-reference collectors stop at nested query scopes so
  nested scopes do not leak aliases or tables into parents.
- `SqlPredicateAnalyzer` and `FragmentReferenceCollector` stop at nested query
  scopes to avoid duplicate traversal/attribution.
- Script text generation (`Sql160ScriptGenerator`) is performed once per
  fragment and once per declaration field where needed.
- Each JOIN still runs its own `ColumnUsageVisitor` over the scope's clause
  fragments; this is intentional for current correctness and isolated per JOIN.
- Large stored procedures scale with scope/JOIN count times clause-fragment
  traversal; no unbounded recursion across nested scopes was introduced.

## Known Limitations and Ambiguous Scenarios

- INSERT statement targets and `INSERT` column mappings are not recorded as DML
  metadata.
- MERGE support is AST review/partial only; no full MERGE analysis.
- UPDATE/DELETE support covers `UpdateSpecification`/`DeleteSpecification` and
  their `FROM`/`WHERE`/SET right-hand sides. `OUTPUT` clauses and SET assignment
  left-hand sides as JOIN usage are not analyzed.
- Comma joins are not modeled as JOIN entries; scopes with comma/multiple
  direct FROM items are marked partial.
- Parenthesized join groups are only partially modeled; outer joins whose
  second side is a parenthesized join group are not emitted as JOIN entries.
- Table variables, table-valued functions, `OPENJSON`, `PIVOT`/`UNPIVOT`, and
  other non-named/non-derived sources are recognized and analyzed
  conservatively (partial status); their internal schema/lineage is not
  modeled.
- Unqualified columns are not resolved to tables; they set ambiguity flags and
  can produce false unused JOIN candidates. Ambiguous scopes/JOINs/fragments
  are never reported as fully analyzed.
- `HasUnqualifiedColumnReferences` is coarse: it can be set by identifiers that
  may resolve to SELECT aliases (for example in ORDER BY).
- DML target resolution only resolves a single-part target written as an alias
  to a named table alias in the statement's `FROM` clause. Other target forms
  retain their written identifiers.
- Aggregate detection uses a fixed function-name set and ignores windowed
  calls; non-standard/aggregate-like functions may leave
  `QueryUsesAggregates` false.
- Multi-part database/server-qualified references are matched by identifier
  suffix, but visibility relies on the exact collected qualified form; some
  shortened qualifiers may not be recognized.
- Dynamic SQL strings, CTE column mappings, and column lineage are not
  analyzed.
- Comparisons are case-insensitive and do not model case-sensitive collations.
- IF/ELSE control flow branches are not a modeled query scope; statement-kind
  tracking applies through nested query scopes and direct DML fragments.
- No automatic JOIN removal is implemented or intended.
