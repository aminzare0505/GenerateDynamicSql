# UPDATE/DELETE JOIN Analysis — Diagnostic Scenarios

Last updated: 2026-12-18

These scenarios were run as diagnostics against the JOIN analysis pipeline to
verify the UPDATE/DELETE extension and to confirm SELECT behavior was preserved.
They are **not a formal test suite** and were not added to the test project.
The diagnostic harness was created in a temporary directory outside the
repository and referenced the built `GenerateDynamicSql` project.

## Scenario Results

### 1. SELECT schema-qualified same-name tables (preserved)

```sql
SELECT c.Id, ac.Id
FROM dbo.Categories c
JOIN archive.Categories ac ON ac.Id = c.Id
WHERE c.IsActive = 1;
```

Observed:

- One JOIN entry for `archive.Categories` alias `ac`.
- `StatementKind = Select`, `IsUsedInSelect = true`, `IsUsed = true`.
- `DataModifications` empty.

### 2. SELECT explicit aliases (preserved)

```sql
SELECT dc.Id, ac.Id
FROM dbo.Categories AS dc
JOIN archive.Categories AS ac ON ac.Id = dc.Id
WHERE ac.IsActive = 1;
```

Observed:

- `ac` has `IsUsedInSelect = true` and `IsUsedInWhere = true`.
- No cross-attribution to `dc` / base table names.

### 3. UPDATE with SET right-hand side dependency

```sql
UPDATE p
SET p.Price = c.PriceMultiplier * p.Price
FROM dbo.Products p
INNER JOIN dbo.Categories c ON c.Id = p.CategoryId
WHERE p.IsActive = 1;
```

Observed:

- JOIN `Categories` alias `c`: `StatementKind = Update`,
  `IsUsedInSet = true`, `IsUsed = true`, `IsDmlTarget = false`.
- `DmlTargetTableName = Products`, `DmlTargetAlias = p` on the JOIN.
- `DataModifications[0]`: target `Products` alias `p`,
  `IsTargetAliasResolved = true`, `HasFromClause = true`,
  `HasWhereClause = true`, `SetClauseColumns = ["p.Price"]`,
  `FromJoinCount = 1`.

### 4. UPDATE with unused JOIN

```sql
UPDATE p
SET p.Price = p.Price * 1.10
FROM dbo.Products p
INNER JOIN dbo.Categories c ON c.Id = p.CategoryId
WHERE p.IsActive = 1;
```

Observed:

- JOIN `c`: `IsUsedInSet = false`, `IsUsed = false`,
  `IsPotentialRemovalCandidate = true`, `RequiresManualReview = true`.

### 5. UPDATE where the target is the joined table

```sql
UPDATE c
SET c.Name = 'Renamed'
FROM dbo.Products p
INNER JOIN dbo.Categories c ON c.Id = p.CategoryId
WHERE p.IsActive = 1;
```

Observed:

- JOIN `Categories` alias `c`: `IsDmlTarget = true`, `IsUsed = true`.
- `DataModifications[0]`: target `Categories` alias `c`,
  `IsTargetAliasResolved = true`, `SetClauseColumns = ["c.Name"]`.

### 6. DELETE with JOIN filter in WHERE

```sql
DELETE p
FROM dbo.Products p
INNER JOIN dbo.Categories c ON c.Id = p.CategoryId
WHERE c.IsDeleted = 1;
```

Observed:

- JOIN `c`: `StatementKind = Delete`, `IsUsedInWhere = true`,
  `IsUsed = true`.
- `DataModifications[0]`: `StatementKind = Delete`, target `Products` alias
  `p`, `HasSetClause = false`, `SetClauseColumns` empty.

### 7. DELETE with unused JOIN

```sql
DELETE p
FROM dbo.Products p
INNER JOIN dbo.Categories c ON c.Id = p.CategoryId
WHERE p.IsActive = 0;
```

Observed:

- JOIN `c`: `IsUsed = false`, `IsPotentialRemovalCandidate = true`,
  `RequiresManualReview = true` (DELETE statement).

### 8. UPDATE with subquery JOIN in SET

```sql
UPDATE dbo.Products
SET Price = (
    SELECT MAX(b.Name)
    FROM dbo.Categories c
    INNER JOIN dbo.Brands b ON b.Id = c.BrandId
    WHERE c.Id = Products.CategoryId
)
WHERE IsActive = 1;
```

Observed:

- Inner JOIN `Brands` alias `b`: `StatementKind = Update`,
  `IsUsedInSelect = true`, `IsUsed = true`.
- DML info: target `Products`, `HasFromClause = false`,
  `FromJoinCount = 0`; the subquery JOIN is in `Analysis.Joins`.

### 9. UPDATE with multiple SET dependencies

```sql
UPDATE p
SET p.Price = c.PriceMultiplier, p.Name = b.Name
FROM dbo.Products p
INNER JOIN dbo.Categories c ON c.Id = p.CategoryId
INNER JOIN dbo.Brands b ON b.Id = p.BrandId
WHERE p.IsActive = 1;
```

Observed:

- Both `Brands`/`b` and `Categories`/`c` have `IsUsedInSet = true` and
  `IsUsed = true`.
- `SetClauseColumns = ["p.Price", "p.Name"]`, `FromJoinCount = 2`.

### 10. UPDATE with reference in another JOIN condition

```sql
UPDATE p
SET p.Price = p.Price
FROM dbo.Products p
INNER JOIN dbo.Categories c ON c.Id = p.CategoryId
INNER JOIN dbo.Brands b ON b.Id = c.BrandId AND b.Name = c.Name
WHERE p.IsActive = 1;
```

Observed:

- `Categories` alias `c`: `IsUsedInOtherJoin = true`, `IsUsed = true`.
- `Brands` alias `b`: only in its own ON condition, so `IsUsed = false`,
  `RequiresManualReview = true`.

### 11. UPDATE with TOP and unused JOIN

```sql
UPDATE TOP (10) p
SET p.Price = p.Price * 1.1
FROM dbo.Products p
INNER JOIN dbo.Categories c ON c.Id = p.CategoryId;
```

Observed:

- JOIN `c`: `QueryUsesTop = true`, `IsUsed = false`,
  `RequiresManualReview = true`.
- DML info: `HasTopClause = true`.

### 12. UPDATE with derived table JOIN

```sql
UPDATE p
SET p.Price = x.NewPrice
FROM dbo.Products p
INNER JOIN (
    SELECT c.Id, c.PriceMultiplier AS NewPrice
    FROM dbo.Categories c
) x ON x.Id = p.CategoryId;
```

Observed:

- JOIN `x`: `IsDerivedTable = true`, `CorrelationAnalysisPerformed = true`,
  `IsUsedInSet = true`, `IsUsed = true`.

### 13. UPDATE with correlated derived table JOIN

```sql
UPDATE p
SET p.Price = p.Price * 1.1
FROM dbo.Products p
INNER JOIN (
    SELECT c.Id, c.PriceMultiplier
    FROM dbo.Categories c
    WHERE c.Id = p.CategoryId
) x ON x.Id = p.CategoryId;
```

Observed:

- JOIN `x`: `IsDerivedTable = true`, `IsCorrelatedDerivedTable = true`,
  `ReferencedOuterAliases = ["p"]`, `CorrelationAnalysisPerformed = true`.
- `x` is not referenced in SET/WHERE, so `IsUsed = false` and
  `RequiresManualReview = true`.

### 14. SELECT alias shadowing (preserved)

```sql
SELECT p.Id
FROM dbo.Products p
INNER JOIN dbo.Categories c ON c.Id = p.CategoryId
WHERE EXISTS (
    SELECT 1
    FROM dbo.Categories c
    WHERE c.Id = p.CategoryId
);
```

Observed:

- Outer JOIN `Categories`/`c` is not marked used by the inner `c` reference;
  `IsUsed = false`, `RequiresManualReview = true`.

### 15. SELECT own ON condition only (preserved)

```sql
SELECT p.Id
FROM dbo.Products p
INNER JOIN dbo.Categories c ON c.Id = p.CategoryId;
```

Observed:

- JOIN `c`: own ON excluded, `IsUsed = false`, `RequiresManualReview = true`.

### 16. INSERT ... SELECT joins

```sql
INSERT INTO dbo.ProductArchive (ProductId, CategoryName)
SELECT p.Id, c.Name
FROM dbo.Products p
INNER JOIN dbo.Categories c ON c.Id = p.CategoryId
WHERE p.IsActive = 0;
```

Observed:

- JOIN `c`: `StatementKind = Insert`, `IsUsedInSelect = true`,
  `IsUsed = true`.
- No `DataModifications` entry (INSERT target metadata not modeled).

### 17. MERGE nested query join (partial support)

```sql
MERGE dbo.ProductSummary AS target
USING
(
    SELECT p.Id AS ProductId, c.Name AS CategoryName
    FROM dbo.Products p
    INNER JOIN dbo.Categories c ON c.Id = p.CategoryId
) AS source
ON source.ProductId = target.ProductId
WHEN MATCHED THEN
    UPDATE SET target.CategoryName = source.CategoryName;
```

Observed:

- JOIN `c`: `StatementKind = Merge`, `AnalysisStatus =
  RequiresManualReview`, `AnalysisConfidence = Low`, `IsUsedInSelect = true`.
- Scope status is `RequiresManualReview`/`Low`.
- No `DataModifications` entry; MERGE target/ON/WHEN not analyzed.

### 18. Unqualified column ambiguity signal

```sql
UPDATE p
SET Price = c.PriceMultiplier
FROM dbo.Products p
INNER JOIN dbo.Categories c ON c.Id = p.CategoryId
WHERE IsActive = 1;
```

Observed:

- JOIN `c`: `HasUnqualifiedColumnReferences = true`, `IsUsedInSet = true`.
- `COUNT(*)` does not set the ambiguity flag.

### 19. Unqualified column keeps unused JOIN under review

```sql
UPDATE p
SET p.Price = p.Price * 1.10
FROM dbo.Products p
INNER JOIN dbo.Categories c ON c.Id = p.CategoryId
WHERE IsActive = 1;
```

Observed:

- JOIN `c`: `HasUnqualifiedColumnReferences = true`, `IsUsed = false`,
  `IsPotentialRemovalCandidate = true`, `RequiresManualReview = true`.
- The report entry mirrors the analysis flags.
- This scenario also requires review because the containing statement is an
  UPDATE.

## Analysis Model and Broader Construct Diagnostics

Additional diagnostics were run with a second temporary harness outside the
repository against the built library. All SQL below parsed with zero parse
errors. These scenarios are diagnostics only; no test-project files were
created, modified, or run. They cover the reusable analysis model (scopes,
predicates/fragments, parameters), query-scope isolation, and the reviewed SQL
constructs.

### 20. Procedure parameters and optional predicates

```sql
CREATE PROCEDURE dbo.SearchProducts
    @Name NVARCHAR(100) = NULL,
    @MinPrice DECIMAL(18, 2) = NULL,
    @OnlyActive BIT = 1 OUTPUT
AS
SELECT p.Id, p.Price, c.Name
FROM dbo.Products p
INNER JOIN dbo.Categories c ON c.Id = p.CategoryId AND c.IsActive = @OnlyActive
WHERE (@Name IS NULL OR p.Name LIKE '%' + @Name + '%')
  AND (@MinPrice IS NULL OR p.Price >= @MinPrice)
  AND p.IsActive = 1;
```

Observed:

- 1 scope (`Select`), 1 JOIN (`Categories`/`c`, used in SELECT), 12 predicates/
  fragments, 3 parameters.
- `@Name`: `ProcedureParameter`, declared, `NVARCHAR`, `Length = 100`,
  `DefaultValue = NULL`, 2 usages, predicates `[1,2,3,4,5]`,
  `CanMakePredicateOptional = true`.
- `@MinPrice`: `ProcedureParameter`, declared, `DECIMAL`, `Precision = 18`,
  `Scale = 2`, 2 usages, predicates `[1,2,6,7,8]`,
  `CanMakePredicateOptional = true`.
- `@OnlyActive`: `ProcedureParameter`, declared, `BIT`, `IsOutput = true`,
  `DefaultValue = 1`, 1 usage, predicates `[10,12]`,
  `CanMakePredicateOptional = false`.
- Predicate 3 (`@Name IS NULL OR p.Name LIKE ...`) and predicate 6
  (`@MinPrice IS NULL OR p.Price >= @MinPrice`) are OR `LogicalGroup` nodes
  with `CanBecomeOptional = true` and `FullyAnalyzed`/`High`.

### 21. UPDATE SET subquery scope and correlated outer references

```sql
UPDATE p
SET p.Price = (
    SELECT MAX(d.Price) * @Factor
    FROM dbo.ProductDetails d
    WHERE d.ProductId = p.Id AND d.CategoryId = c.Id
)
FROM dbo.Products p
INNER JOIN dbo.Categories c ON c.Id = p.CategoryId AND c.IsActive = @OnlyActive
WHERE p.Id > @MinId AND (@Factor IS NULL OR @Factor > 0);
```

Observed:

- 2 scopes: scope 1 `Update` (parent null), child scope 2 `Select` with
  `StatementKind = Update`, `OuterReferencedAliases = [c, p]`, tables
  `[ProductDetails: d]`; both `FullyAnalyzed`/`High`.
- 1 JOIN (`Categories`/`c`) in scope 1, `StatementKind = Update`,
  `IsUsedInSet = true`, `IsUsed = true`.
- `DataModifications[0]`: `ScopeId = 1`, target `Products`/`p`,
  `IsTargetAliasResolved = true`, `FromJoinCount = 1`,
  `SetClauseColumns = [p.Price]`.
- `@Factor` has usages in both scopes (scope 1 WHERE and scope 2 SELECT) and
  `CanMakePredicateOptional = true` from the WHERE OR group;
  `@MinId` usage in scope 1 WHERE only.

### 22. DELETE with correlated EXISTS / NOT EXISTS

```sql
DELETE p
FROM dbo.Products p
INNER JOIN dbo.Categories c ON c.Id = p.CategoryId
WHERE EXISTS (
    SELECT 1
    FROM dbo.ProductDetails d
    WHERE d.ProductId = p.Id AND d.CategoryId = c.Id
) AND NOT EXISTS (
    SELECT 1
    FROM dbo.Brands b
    INNER JOIN dbo.CategoryBrands cb ON cb.BrandId = b.Id
    WHERE cb.CategoryId = c.Id AND b.IsActive = 1
);
```

Observed:

- 3 scopes: scope 1 `Delete` (`PartiallyAnalyzed`/`Medium` because its WHERE
  EXISTS fragments are partial) with children scopes 2 and 3.
- Scope 2 (`Select`, `StatementKind = Delete`) tables `[ProductDetails: d]`,
  outer refs `[c, p]`.
- Scope 3 (`Select`, `StatementKind = Delete`) tables
  `[Brands: b, CategoryBrands: cb]`, outer refs `[c]`.
- Joins: `Categories`/`c` in scope 1 (used in WHERE), `CategoryBrands`/`cb` in
  scope 3 (used in WHERE), both `FullyAnalyzed`/`High`.
- EXISTS predicates use `PredicateType.Exists`; NOT EXISTS adds a
  `LogicalGroup` with `LogicalOperator.Not` and `IsNegated = true`; EXISTS
  fragments are `PartiallyAnalyzed`/`Medium`, leaf WHERE predicates in child
  scopes are `FullyAnalyzed`/`High`.
- `DataModifications[0]`: `StatementKind = Delete`, target `Products`/`p`,
  `FromJoinCount = 1`.

### 23. Table variable, table-valued function, and OPENJSON sources

```sql
DECLARE @ids TABLE (Id INT NOT NULL);
DECLARE @factor INT = 2;
SELECT p.Id, f.Score, j.[Name]
FROM dbo.Products p
INNER JOIN @ids i ON i.Id = p.Id
CROSS APPLY dbo.GetScores(p.Id, @factor) f
CROSS APPLY OPENJSON(p.Metadata) WITH ([Name] NVARCHAR(100) '$.name') j
WHERE p.IsActive = 1;
```

Observed:

- 1 scope (`Select`, `PartiallyAnalyzed`/`Medium`), tables
  `[Products NamedTable p, @ids TableVariable i, GetScores TableValuedFunction f,
  j OpenJson j]`, aliases `[p, i, f, j]`.
- Joins: `j`/`j` (`OpenJson`, partial) and `GetScores`/`f`
  (`TableValuedFunction`, partial) used in SELECT; `@ids`/`i`
  (`TableVariable`, partial) unused, potential removal candidate, requires
  manual review.
- Parameters: `@ids` (`TableVariable`, declared, `DataType = TABLE`);
  `@factor` (`LocalVariable`, declared, `INT`, `DefaultValue = 2`, one FROM
  source usage in the TVF arguments).

### 24. PIVOT nested scope

```sql
SELECT p.Id, x.[1]
FROM dbo.Products p
INNER JOIN (
    SELECT CategoryId, [1]
    FROM dbo.Sales
    PIVOT (SUM(Amount) FOR Quarter IN ([1],[2],[3])) AS pv
) x ON x.CategoryId = p.Id;
```

Observed:

- 2 scopes: scope 1 (`Select`, partial) tables `[Products p, x DerivedTable]`;
  child scope 2 (`Select`, partial) tables `[pv Pivot, Sales NamedTable]`,
  aliases `[pv]`.
- JOIN `x`/`x` (`DerivedTable`, partial) used in SELECT.
- PIVOT source `pv` is recognized as a table source in scope 2; PIVOT output
  lineage is not modeled.

### 25. MERGE with nested query join

```sql
MERGE dbo.ProductSummary AS target
USING (
    SELECT p.Id AS ProductId, c.Name AS CategoryName
    FROM dbo.Products p
    INNER JOIN dbo.Categories c ON c.Id = p.CategoryId
) AS source ON source.ProductId = target.ProductId
WHEN MATCHED THEN UPDATE SET target.CategoryName = source.CategoryName;
```

Observed:

- 1 scope (`Select`, `StatementKind = Merge`, `RequiresManualReview`/`Low`),
  tables `[Products p, Categories c]`.
- JOIN `Categories`/`c` (`NamedTable`, `StatementKind = Merge`,
  `RequiresManualReview`/`Low`) used in SELECT.
- No `DataModifications` entry; MERGE target, ON clause, and WHEN actions are
  not analyzed (documented limitation; no full MERGE support).

### 26. Comma join scope status

```sql
SELECT p.Id, c.Name
FROM dbo.Products p, dbo.Categories c
WHERE c.Id = p.CategoryId;
```

Observed:

- 1 scope (`Select`, `PartiallyAnalyzed`/`Medium`), tables `[p, c]`, aliases
  `[p, c]`, 0 JOIN entries.
- WHERE predicate `c.Id = p.CategoryId` is still analyzed as
  `FullyAnalyzed`/`High`.
- Comma-separated FROM items are not modeled as JOIN entries.

### 27. Parenthesized join group

```sql
SELECT p.Id
FROM dbo.Products p
LEFT JOIN (dbo.Categories c INNER JOIN dbo.Brands b ON b.Id = c.BrandId)
    ON c.Id = p.CategoryId;
```

Observed:

- 1 scope (`Select`, `PartiallyAnalyzed`/`Medium`), tables `[p, c, b]`, aliases
  `[p, c, b]`.
- 1 JOIN entry: inner `Brands`/`b`, unused, potential removal candidate,
  requires manual review.
- Outer LEFT JOIN against the parenthesized join group is not emitted as a JOIN
  entry; its ON predicate `c.Id = p.CategoryId` and inner ON predicate
  `b.Id = c.BrandId` are analyzed as predicates (`JoinOn`).

### 28. Unqualified column in own JOIN ON condition

```sql
SELECT p.Id
FROM dbo.Products p
LEFT JOIN dbo.Categories c ON Id = c.Id;
```

Observed:

- Scope `Ambiguous`/`Low`.
- JOIN `Categories`/`c`: `TableSourceKind = NamedTable`,
  `HasUnqualifiedColumnReferences = true`, `AnalysisStatus = Ambiguous`,
  `AnalysisConfidence = Low`, `IsUsed = false`,
  `IsPotentialRemovalCandidate = true`, `RequiresManualReview = true`.
- ON predicate `Id = c.Id` (fragment `Comparison`, `JoinOn`) is
  `Ambiguous`/`Low` with `HasUnqualifiedColumnReferences = true`,
  `ReferencedColumns = [c.Id]`, and SQL text `Id = c.Id`.

### 29. Nested subquery scope isolation and alias shadowing

```sql
SELECT p.Id
FROM dbo.Products p
LEFT JOIN dbo.Categories c ON c.Id = p.CategoryId
WHERE EXISTS (
    SELECT 1
    FROM dbo.Flags f
    INNER JOIN dbo.Other o ON o.Id = f.Id
        AND o.Id = (SELECT c.Id FROM dbo.Dummy c WHERE c.Id = o.Id)
    WHERE c.Id = f.Id
);
```

Observed:

- 3 scopes: scope 1 (`Products/Categories`, child scope 2), scope 2
  (`Flags/Other`, parent 1, child scope 3, `OuterReferencedAliases = [c]`),
  scope 3 (`Dummy` alias `c`, parent 2, `OuterReferencedAliases = [o]`).
- Scope 3's alias `c` shadows the outer `c` and is not reported as an outer
  reference to scope 1; outer `Categories`/`c` (scope 1) is used in WHERE,
  `Other`/`o` (scope 2) is unused, potential removal candidate, requires manual
  review.
- Predicates show nested-subquery fragments as `PartiallyAnalyzed`/`Medium`
  while leaf predicates inside the nested scopes are `FullyAnalyzed`/`High`.

### 30. Direct DeleteSpecification fragment

Passing `DeleteStatement.DeleteSpecification` directly to analysis (instead of
the full script) produces the same result as the full DELETE scenario:

- 1 scope (`Delete`, `FullyAnalyzed`/`High`), tables `[Products p, Categories c]`.
- 1 JOIN (`Categories`/`c`) used in WHERE, `StatementKind = Delete`.
- `DataModifications[0]`: `ScopeId = 1`, `StatementKind = Delete`, target
  `Products`/`p`, `FromJoinCount = 1`.

### 31. Window function, CASE, DISTINCT, TOP, GROUP BY, HAVING, EXISTS

```sql
SELECT DISTINCT TOP (@n)
    p.Id,
    CASE WHEN c.Id IS NOT NULL
         THEN ROW_NUMBER() OVER (PARTITION BY c.Id ORDER BY p.Id)
         ELSE 0 END AS rn
FROM dbo.Products p
LEFT JOIN dbo.Categories c ON c.Id = p.CategoryId
WHERE p.Id > @n
  AND NOT EXISTS (SELECT 1 FROM dbo.Brands b WHERE b.Id = p.BrandId)
GROUP BY p.Id, c.Id
HAVING COUNT(p.Id) > 0
ORDER BY p.Id;
```

Observed:

- 2 scopes: scope 1 (`Select`, `PartiallyAnalyzed`/`Medium` due to the EXISTS
  fragment, `QueryUsesDistinct = true`, `QueryUsesAggregates = true`,
  `QueryUsesTop = true`), child scope 2 (`Brands`/`b`, outer refs `[p]`,
  `FullyAnalyzed`/`High`).
- JOIN `Categories`/`c` (`NamedTable`, `FullyAnalyzed`/`High`) used in SELECT.
- Predicates include WHERE (`Comparison`, `LogicalGroup` And, NOT/EXISTS),
  HAVING (`COUNT(p.Id) > 0`), and JOIN ON (`c.Id = p.CategoryId`).
- `@n` is `ReferenceOnly`, one usage in WHERE and one in TOP (`Clause = Other`),
  predicates `[1,2]`.
- Window function `ROW_NUMBER() OVER (...)` does not by itself set
  `QueryUsesAggregates`; the HAVING aggregate does.

### 32. CTE, UNION ALL, and recursive CTE

```sql
WITH CategoryTree AS (
    SELECT c.Id, c.ParentId, c.Name
    FROM dbo.Categories c
    WHERE c.ParentId IS NULL
    UNION ALL
    SELECT c.Id, c.ParentId, c.Name
    FROM dbo.Categories c
    INNER JOIN CategoryTree ct ON ct.Id = c.ParentId
)
SELECT ct.Id, b.Name
FROM CategoryTree ct
LEFT JOIN dbo.Brands b ON b.Id = ct.BrandId;
```

Observed:

- 3 root scopes (`ParentScopeId = null`): outer SELECT and both CTE branches.
- CTE reference `CategoryTree` is treated as a named table source
  (`StatementKind = Select`); JOIN `Brands`/`b` in the outer scope is used in
  SELECT; JOIN `CategoryTree`/`ct` in the recursive branch is unused, potential
  removal candidate, requires manual review.
- No CTE column-mapping/lineage metadata is produced.

A non-recursive CTE with `UNION ALL` also produced 3 root scopes (two UNION
branches and the CTE body) and 3 JOIN entries, each associated with its own
scope; UNION branches are not linked as parent/child.

### 33. OUTER APPLY with table-valued function

```sql
SELECT p.Id, x.Score
FROM dbo.Products p
OUTER APPLY dbo.GetScore(p.Id) x
WHERE p.IsActive = 1;
```

Observed:

- 1 scope (`Select`, `PartiallyAnalyzed`/`Medium`), tables
  `[Products p, GetScore TableValuedFunction x]`, aliases `[p, x]`.
- JOIN `GetScore`/`x`: `TableSourceKind = TableValuedFunction`,
  `PartiallyAnalyzed`/`Medium`, `IsUsedInSelect = true`, `IsUsed = true`.

### 34. UNPIVOT as a table source

```sql
SELECT u.Id, u.Quarter, u.Amount
FROM (
    SELECT Id, [Q1], [Q2]
    FROM dbo.Sales
) s
UNPIVOT (
    Amount FOR Quarter IN ([Q1], [Q2])
) u
WHERE u.Amount > 0;
```

Observed:

- 2 scopes: outer (`Select`, `PartiallyAnalyzed`/`Medium`) tables
  `[u Unpivot, s DerivedTable]`, aliases `[u]`; child (`Sales` named table).
- 0 JOIN entries; WHERE predicate `u.Amount > 0` is `FullyAnalyzed`/`High`.

### 35. Multiple levels of derived tables

```sql
SELECT outerq.Id, c.Name
FROM (
    SELECT innerq.Id, innerq.CategoryId
    FROM (
        SELECT p.Id, p.CategoryId, x.Factor
        FROM dbo.Products p
        INNER JOIN (SELECT Id, Factor FROM dbo.Factors WHERE Factor > 0) x
            ON x.Id = p.Id
        WHERE p.IsActive = 1
    ) innerq
) outerq
INNER JOIN dbo.Categories c ON c.Id = outerq.CategoryId
WHERE outerq.Id > 0;
```

Observed:

- 4 scopes linked parent → child (scope 1 → 2 → 3 → 4); scope 4 is the
  `Factors` query and is `Ambiguous`/`Low` because of unqualified `Factor > 0`.
- JOIN `Categories`/`c` in scope 1 (`NamedTable`, fully analyzed) used in
  SELECT; JOIN `x`/`x` in scope 3 (`DerivedTable`, `PartiallyAnalyzed`/`Medium`)
  used in SELECT.
- Each derived-table query is analyzed in its own child scope; full predicate
  trees are available per scope.

### 36. UPDATE with multiple JOINs and nested WHERE subquery

```sql
UPDATE p
SET p.Price = c.PriceMultiplier * p.Price, p.Name = b.Name
FROM dbo.Products p
INNER JOIN dbo.Categories c ON c.Id = p.CategoryId
INNER JOIN dbo.Brands b ON b.Id = p.BrandId
WHERE EXISTS (
    SELECT 1
    FROM dbo.ProductDetails d
    INNER JOIN dbo.Suppliers s ON s.Id = d.SupplierId
    WHERE d.ProductId = p.Id AND s.IsActive = 1 AND c.Id = d.CategoryId
);
```

Observed:

- 2 scopes: UPDATE scope 1 (partial due to EXISTS fragment) with child scope 2
  (`Select`, `StatementKind = Update`, tables `[d, s]`, outer refs `[c, p]`).
- DML metadata: target `Products`/`p`, resolved, `FromJoinCount = 2`,
  `SetClauseColumns = [p.Price, p.Name]`.
- JOINs: `Brands`/`b` (scope 1, used in SET), `Categories`/`c` (scope 1, used in
  SET and WHERE), `Suppliers`/`s` (scope 2, used in WHERE); all
  `FullyAnalyzed`/`High`.
- Predicate tree includes the outer EXISTS (partial) and child WHERE/ON
  predicates (fully analyzed with referenced columns including outer `p`/`c`).

### 37. Unqualified SELECT * usage

```sql
SELECT *
FROM dbo.Products p
LEFT JOIN dbo.Categories c ON c.Id = p.CategoryId
WHERE p.IsActive = 1;
```

Observed:

- 1 scope (`Select`, `FullyAnalyzed`/`High`), 1 JOIN `Categories`/`c`:
  `IsUsedInSelect = true`, `IsUsed = true`, `IsPotentialRemovalCandidate = false`.
- WHERE predicate `p.IsActive = 1` is separated from the JOIN ON predicate.
