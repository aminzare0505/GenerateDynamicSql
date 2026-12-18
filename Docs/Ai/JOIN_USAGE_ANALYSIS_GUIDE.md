# JOIN Usage Analysis — Operator / Developer Guide

Last updated: 2026-12-16

## How to Invoke

Parse the SQL with ScriptDom and pass the parsed fragment to the pipeline:

```csharp
var parser = new TSql160Parser(initialQuotedIdentifiers: true);

using var reader = new StringReader(sql);
var fragment = parser.Parse(reader, out var errors);

if (errors.Count > 0)
{
    // Handle parse errors; the analyzer expects a parsed AST.
}

var pipeline = new SqlJoinAnalysisPipeline();
var result = pipeline.Analyze(fragment);
```

`result` contains:

- `result.Analysis` — `SqlJoinUsageAnalysisResult` with detailed
  `SqlJoinInfo` entries.
- `result.Report` — `SqlJoinReport` with consolidated `SqlJoinReportEntry`
  entries plus computed lists:
  - `JoinCount`
  - `PotentialRemovalCandidates`
  - `JoinsRequiringManualReview`

You can also call `new SqlJoinUsageAnalyzer().Analyze(fragment)` directly if you
only need the analysis. `SqlJoinReportBuilder.Build(analysis)` creates the report
from an existing analysis.

## Interpreting Analysis Results

For each JOIN entry, check:

- `TableName`, `Alias`, `JoinType` identify what was joined.
- Clause flags show where the JOIN was referenced:
  `IsUsedInSelect`, `IsUsedInWhere`, `IsUsedInOtherJoin`,
  `IsUsedInGroupBy`, `IsUsedInHaving`, `IsUsedInOrderBy`.
- `IsUsed` is true if any clause flag is true.
- `IsPotentialRemovalCandidate` is `true` when `IsUsed` is false. Treat it as a
  **flag for review**, not permission to delete the JOIN.
- `RequiresManualReview` is true for unused JOINs that lack an ON condition, can
  multiply or filter rows, involve derived tables, or occur with DISTINCT,
  aggregates, or TOP. In practice most unused JOINs require review.
- `HasJoinCondition` reports whether an ON condition exists.
- `CanMultiplyRows` and `CanFilterLeftRows` describe the JOIN type's row-set
  impact.
- `QueryUsesDistinct`, `QueryUsesAggregates`, `QueryUsesTop` describe the query
  shape.
- `IsDerivedTable`, `IsCorrelatedDerivedTable`,
  `ReferencedOuterAliases`, and `CorrelationAnalysisPerformed` describe derived
  table correlation.

## Interpreting Report Results

`result.Report` mirrors `result.Analysis` one-to-one:

- `Report.JoinCount` equals `Analysis.Joins.Count`.
- Each report entry carries the same table, alias, type, usage flags, and
  derived/correlation fields as its analysis entry.
- `PotentialRemovalCandidates` is the set of entries with
  `IsPotentialRemovalCandidate == true`.
- `JoinsRequiringManualReview` is the set of entries with
  `RequiresManualReview == true`.
- `Analysis.PotentiallyUnusedJoins` selects the same `!IsUsed` set as
  `Report.PotentialRemovalCandidates`.

Example expected outcomes:

- Schema-qualified same-name tables: `archive.Categories.Id` marks the
  `archive.Categories` JOIN used; `dbo.Categories` remains unused and requires
  manual review.
- Aliased same-name tables: with `dc` and `ac`, `ac.Id` marks only `ac` used;
  `dc` is unused and requires manual review.
- A JOIN whose own ON condition references its own table does not become used
  solely for that reason. References from other JOIN conditions set
  `IsUsedInOtherJoin`.

## Investigating Unexpected `IsUsed` Results

1. Print the clause flags (`IsUsedInSelect`, `IsUsedInWhere`,
   `IsUsedInOtherJoin`, etc.) to find where the analyzer attributed usage.
2. Verify the SQL uses the exposed qualifier correctly:
   - If the table has an alias, references must use the alias, not the table
     name.
   - If the table is unaliased and schema-qualified, check whether the reference
     exactly matches the collected schema-qualified name.
3. Check nested query scopes for alias shadowing. A qualifier defined in an
   inner query should not count for an outer JOIN; vice versa, a reference from
   a subquery to an outer alias may legitimately mark the outer JOIN used.
4. Check whether the reference occurs in another JOIN's ON condition rather
   than in WHERE/SELECT.
5. If the table is a derived table, inspect `IsCorrelatedDerivedTable` and
   `ReferencedOuterAliases`.
6. Look for unsupported constructs from the limitations section below, such as
   unqualified columns, table-valued functions, table variables, or
   `PIVOT`/`UNPIVOT`.
7. Confirm whether the query has unqualified `SELECT *`; that conservatively
   marks all root-scope JOINs used in SELECT.

## Diagnostic Logging

The JOIN analysis library currently has no runtime diagnostic logging
configuration. Temporary unconditional `Console.WriteLine` debug output was
removed from `ColumnUsageVisitor` during stabilization. For investigation, use
a debugger breakpoint in `ColumnUsageVisitor`/`JoinQueryVisitor`, or inspect the
returned `SqlJoinAnalysisPipelineResult` and log the flags from your own caller.

## What the Analyzer Does Not Guarantee

- It does not prove a JOIN is safe to remove. `IsPotentialRemovalCandidate`
  means only that no usage was detected; `RequiresManualReview` exists because
  row multiplication/filtering and query shape can change results.
- It does not remove or rewrite JOINs.
- It does not resolve unqualified columns, column lineage, CTE column mappings,
  dynamic SQL strings, or non-SELECT statement joins.
- It does not analyze every ScriptDom table-reference kind or fully model
  parenthesized joins.
- It does not detect all aggregate forms or collation-specific name rules.
- It does not execute SQL or alter the database.
