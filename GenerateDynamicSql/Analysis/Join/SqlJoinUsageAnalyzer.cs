using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Analysis.Join
{
    using GenerateDynamicSql.Models.Join;
    using GenerateDynamicSql.Models.Results.Join;
    using Microsoft.SqlServer.TransactSql.ScriptDom;

    /// <summary>
    /// Analyzes JOIN operations and their column usage in a SQL fragment.
    /// </summary>
    public sealed class SqlJoinUsageAnalyzer
    {
        /// <summary>
        /// Analyzes JOIN operations and their column usage in a SQL fragment.
        /// </summary>
        /// <param name="fragment">The SQL fragment to analyze.</param>
        /// <returns>The JOIN usage analysis result.</returns>
        public SqlJoinUsageAnalysisResult Analyze(TSqlFragment fragment)
        {
            ArgumentNullException.ThrowIfNull(fragment);

            var visitor = new JoinQueryVisitor();
            fragment.Accept(visitor);

            return new SqlJoinUsageAnalysisResult
            {
                Joins = visitor.Joins,
                DataModifications = visitor.DataModifications,
                QueryScopes = visitor.Scopes,
                Predicates = visitor.Predicates,
                Fragments = visitor.Fragments,
                Parameters = visitor.Parameters
            };
        }

            private sealed class JoinQueryVisitor : TSqlFragmentVisitor
            {
                private static readonly HashSet<string> AggregateFunctionNames =
                    new(StringComparer.OrdinalIgnoreCase)
                    {
                        "COUNT",
                        "SUM",
                        "AVG",
                        "MIN",
                        "MAX"
                    };

                private readonly List<SqlJoinInfo> _joins = new();
                private readonly List<SqlDataModificationInfo> _dataModifications = new();
                private readonly Stack<HashSet<string>> _aliasScopes = new();
                private readonly Stack<SqlStatementKind> _statementKindScopes = new();
                private readonly Stack<int> _scopeIds = new();
                private readonly SqlAnalysisModelCollector _analysisModel = new();
                private readonly SqlDerivedTableDependencyAnalyzer
                    _derivedTableDependencyAnalyzer = new();

                public IReadOnlyList<SqlJoinInfo> Joins => _joins;

                public IReadOnlyList<SqlDataModificationInfo> DataModifications =>
                    _dataModifications;

                public IReadOnlyList<SqlQueryScopeInfo> Scopes => _scopes
                    ??= _analysisModel.BuildScopes();

                public IReadOnlyList<SqlPredicateInfo> Predicates =>
                    _analysisModel.Predicates;

                public IReadOnlyList<SqlQueryFragmentInfo> Fragments =>
                    _analysisModel.Fragments;

                public IReadOnlyList<SqlParameterAnalysisInfo> Parameters =>
                    _parameters ??= _analysisModel.BuildParameters();

                private IReadOnlyList<SqlQueryScopeInfo>? _scopes;
                private IReadOnlyList<SqlParameterAnalysisInfo>? _parameters;

                private SqlStatementKind CurrentStatementKind =>
                    _statementKindScopes.Count > 0
                        ? _statementKindScopes.Peek()
                        : SqlStatementKind.Select;

                public override void ExplicitVisit(SelectStatement node)
                {
                    VisitStatement(node, SqlStatementKind.Select);
                }

                public override void ExplicitVisit(InsertStatement node)
                {
                    VisitStatement(node, SqlStatementKind.Insert);
                }

                public override void ExplicitVisit(UpdateStatement node)
                {
                    VisitStatement(node, SqlStatementKind.Update);
                }

                public override void ExplicitVisit(DeleteStatement node)
                {
                    VisitStatement(node, SqlStatementKind.Delete);
                }

                public override void ExplicitVisit(MergeStatement node)
                {
                    VisitStatement(node, SqlStatementKind.Merge);
                }

                public override void ExplicitVisit(ProcedureParameter node)
                {
                    _analysisModel.AddParameterDeclaration(
                        node,
                        isProcedureParameter: true);
                    base.ExplicitVisit(node);
                }

                public override void ExplicitVisit(DeclareVariableElement node)
                {
                    if (node is not ProcedureParameter)
                    {
                        _analysisModel.AddParameterDeclaration(
                            node,
                            isProcedureParameter: false);
                    }

                    base.ExplicitVisit(node);
                }

                public override void ExplicitVisit(DeclareTableVariableStatement node)
                {
                    _analysisModel.AddTableVariableDeclaration(node);
                    base.ExplicitVisit(node);
                }

                private void VisitStatement(
                    TSqlStatement node,
                    SqlStatementKind statementKind)
                {
                    _statementKindScopes.Push(statementKind);

                    try
                    {
                        base.ExplicitVisit(node);
                    }
                    finally
                    {
                        _statementKindScopes.Pop();
                    }
                }

                public override void ExplicitVisit(UpdateSpecification node)
                {
                    VisitDataModification(node, node.SetClauses);
                }

                public override void ExplicitVisit(DeleteSpecification node)
                {
                    VisitDataModification(node, Array.Empty<SetClause>());
                }

                private void VisitDataModification(
                    UpdateDeleteSpecificationBase node,
                    IList<SetClause> setClauses)
                {
                    if (_statementKindScopes.Count > 0)
                    {
                        VisitDataModificationCore(node, setClauses);
                        return;
                    }

                    // When the analyzer is given an UpdateSpecification or
                    // DeleteSpecification fragment directly, establish its
                    // statement context for nested query scopes too.
                    var statementKind = node is UpdateSpecification
                        ? SqlStatementKind.Update
                        : SqlStatementKind.Delete;

                    _statementKindScopes.Push(statementKind);

                    try
                    {
                        VisitDataModificationCore(node, setClauses);
                    }
                    finally
                    {
                        _statementKindScopes.Pop();
                    }
                }

                private void VisitDataModificationCore(
                    UpdateDeleteSpecificationBase node,
                    IList<SetClause> setClauses)
                {
                    var aliasCollector = new SqlTableAliasCollectorVisitor();

                    node.FromClause?.Accept(aliasCollector);

                    var localAliases = new HashSet<string>(
                        aliasCollector.Aliases,
                        StringComparer.OrdinalIgnoreCase);

                    // The target table is visible to subqueries even when it is
                    // not repeated in the FROM clause.
                    AddTargetExposedNames(node.Target, localAliases);

                    var outerScopeAliases = new HashSet<string>(
                        _aliasScopes.SelectMany(scope => scope),
                        StringComparer.OrdinalIgnoreCase);

                    var visibleAliases = new HashSet<string>(
                        outerScopeAliases,
                        StringComparer.OrdinalIgnoreCase);

                    visibleAliases.UnionWith(localAliases);

                    var statementKind = CurrentStatementKind;
                    var scopeKind = node is UpdateSpecification
                        ? SqlQueryScopeKind.Update
                        : SqlQueryScopeKind.Delete;

                    var joins = CollectJoins(node.FromClause);
                    var queryUsesTop = node.TopRowFilter != null;

                    var scopeId = RegisterScope(
                        scopeKind,
                        statementKind,
                        node.FromClause,
                        node.Target,
                        localAliases,
                        outerScopeAliases,
                        node,
                        queryUsesDistinct: false,
                        queryUsesAggregates: false,
                        queryUsesTop);

                    _aliasScopes.Push(localAliases);
                    _scopeIds.Push(scopeId);

                    try
                    {
                        AnalyzeDataModification(
                            node,
                            setClauses,
                            visibleAliases,
                            localAliases,
                            scopeId,
                            joins,
                            queryUsesTop);

                        AnalyzeScopePredicates(
                            scopeId,
                            node.WhereClause?.SearchCondition,
                            havingCondition: null,
                            joins);

                        AnalyzeScopeParameterUsagesForDataModification(
                            node,
                            setClauses,
                            scopeId);

                        base.ExplicitVisit(node);
                    }
                    finally
                    {
                        _scopeIds.Pop();
                        _aliasScopes.Pop();
                    }
                }

                public override void ExplicitVisit(QuerySpecification node)
                {
                    var aliasCollector = new SqlTableAliasCollectorVisitor();

                    node.FromClause?.Accept(aliasCollector);

                    var localAliases = new HashSet<string>(
                        aliasCollector.Aliases,
                        StringComparer.OrdinalIgnoreCase);

                    var outerScopeAliases = new HashSet<string>(
                        _aliasScopes.SelectMany(scope => scope),
                        StringComparer.OrdinalIgnoreCase);

                    var visibleAliases = new HashSet<string>(
                        outerScopeAliases,
                        StringComparer.OrdinalIgnoreCase);

                    visibleAliases.UnionWith(localAliases);

                    var queryUsesDistinct =
                        node.UniqueRowFilter == UniqueRowFilter.Distinct;
                    var queryUsesAggregates =
                        QueryUsesAggregateFunctions(node);
                    var queryUsesTop = node.TopRowFilter != null;

                    var joins = CollectJoins(node.FromClause);

                    var scopeId = RegisterScope(
                        SqlQueryScopeKind.Select,
                        CurrentStatementKind,
                        node.FromClause,
                        target: null,
                        localAliases,
                        outerScopeAliases,
                        node,
                        queryUsesDistinct,
                        queryUsesAggregates,
                        queryUsesTop);

                    _aliasScopes.Push(localAliases);
                    _scopeIds.Push(scopeId);

                    try
                    {
                        AnalyzeQuery(
                            node,
                            visibleAliases,
                            localAliases,
                            scopeId,
                            joins,
                            queryUsesDistinct,
                            queryUsesAggregates,
                            queryUsesTop);

                        AnalyzeScopePredicates(
                            scopeId,
                            node.WhereClause?.SearchCondition,
                            node.HavingClause?.SearchCondition,
                            joins);

                        AnalyzeScopeParameterUsagesForQuery(node, scopeId);

                        base.ExplicitVisit(node);
                    }
                    finally
                    {
                        _scopeIds.Pop();
                        _aliasScopes.Pop();
                    }
                }

                private int RegisterScope(
                    SqlQueryScopeKind queryKind,
                    SqlStatementKind statementKind,
                    FromClause? fromClause,
                    TableReference? target,
                    IReadOnlyCollection<string> localAliases,
                    IReadOnlyCollection<string> outerScopeAliases,
                    TSqlFragment root,
                    bool queryUsesDistinct,
                    bool queryUsesAggregates,
                    bool queryUsesTop)
                {
                    var tableCollector = new ScopeTableCollectorVisitor();
                    fromClause?.Accept(tableCollector);

                    var targetIsTableVariable = false;

                    if (target is NamedTableReference namedTarget)
                    {
                        var targetTableName =
                            namedTarget.SchemaObject?.BaseIdentifier?.Value;
                        var targetAlias = namedTarget.Alias?.Value;

                        if (!string.IsNullOrWhiteSpace(targetTableName))
                        {
                            var alreadyPresent =
                                tableCollector.Tables.Any(t =>
                                    !string.IsNullOrWhiteSpace(targetAlias)
                                        ? string.Equals(
                                            t.Alias,
                                            targetAlias,
                                            StringComparison.OrdinalIgnoreCase)
                                        : string.Equals(
                                                t.TableName,
                                                targetTableName,
                                                StringComparison.OrdinalIgnoreCase) ||
                                          string.Equals(
                                                t.Alias,
                                                targetTableName,
                                                StringComparison.OrdinalIgnoreCase));

                            if (!alreadyPresent)
                            {
                                tableCollector.Tables.Add(new SqlScopeTableInfo
                                {
                                    TableName = targetTableName!,
                                    TableIdentifiers = namedTarget.SchemaObject?.Identifiers
                                        ?.Select(x => x.Value)
                                        .ToArray()
                                        ?? Array.Empty<string>(),
                                    Alias = targetAlias,
                                    IsDerivedTable = false,
                                    SourceKind = SqlTableSourceKind.NamedTable
                                });
                            }
                        }
                    }
                    else if (target is VariableTableReference variableTarget &&
                             !string.IsNullOrWhiteSpace(variableTarget.Variable?.Name))
                    {
                        targetIsTableVariable = true;

                        var targetTableName = variableTarget.Variable!.Name;
                        var targetAlias = variableTarget.Alias?.Value;

                        var alreadyPresent =
                            tableCollector.Tables.Any(t =>
                                !string.IsNullOrWhiteSpace(targetAlias)
                                    ? string.Equals(
                                        t.Alias,
                                        targetAlias,
                                        StringComparison.OrdinalIgnoreCase)
                                    : string.Equals(
                                        t.TableName,
                                        targetTableName,
                                        StringComparison.OrdinalIgnoreCase));

                        if (!alreadyPresent)
                        {
                            tableCollector.Tables.Add(new SqlScopeTableInfo
                            {
                                TableName = targetTableName,
                                TableIdentifiers = new[] { targetTableName },
                                Alias = targetAlias,
                                IsDerivedTable = false,
                                SourceKind = SqlTableSourceKind.TableVariable
                            });
                        }
                    }

                    var parentScopeId = _scopeIds.Count > 0
                        ? _scopeIds.Peek()
                        : (int?)null;

                    var scopeId = _analysisModel.RegisterScope(
                        parentScopeId,
                        queryKind,
                        statementKind,
                        tableCollector.Tables,
                        localAliases,
                        queryUsesDistinct,
                        queryUsesAggregates,
                        queryUsesTop,
                        root.StartOffset,
                        root.FragmentLength);

                    if (tableCollector.UnsupportedReferenceCount > 0)
                        _analysisModel.RecordScopeUnsupported(scopeId);

                    if (tableCollector.HasPartialReference || targetIsTableVariable)
                        _analysisModel.RecordScopePartial(scopeId);

                    // Multiple direct FROM items represent a comma join or
                    // another uncoupled table source, which is not modeled as
                    // a JOIN node by this analyzer.
                    if (fromClause != null &&
                        fromClause.TableReferences.Count > 1)
                    {
                        _analysisModel.RecordScopePartial(scopeId);
                    }

                    if (outerScopeAliases.Count > 0)
                    {
                        var outerVisitor = new ScopeOuterReferenceVisitor(
                            root,
                            localAliases,
                            outerScopeAliases);

                        root.Accept(outerVisitor);

                        _analysisModel.SetOuterReferencedAliases(
                            scopeId,
                            outerVisitor.ReferencedAliases);
                    }

                    return scopeId;
                }

                private void AnalyzeScopePredicates(
                    int scopeId,
                    BooleanExpression? whereCondition,
                    BooleanExpression? havingCondition,
                    IReadOnlyList<JoinTableReference> joins)
                {
                    var analyzer = new SqlPredicateAnalyzer(
                        _analysisModel,
                        scopeId);

                    if (whereCondition != null)
                    {
                        analyzer.Analyze(
                            whereCondition,
                            SqlAnalysisClause.Where);
                    }

                    if (havingCondition != null)
                    {
                        analyzer.Analyze(
                            havingCondition,
                            SqlAnalysisClause.Having);
                    }

                    foreach (var join in joins)
                    {
                        if (join is QualifiedJoin qualifiedJoin &&
                            qualifiedJoin.SearchCondition != null)
                        {
                            analyzer.Analyze(
                                qualifiedJoin.SearchCondition,
                                SqlAnalysisClause.JoinOn);
                        }
                    }
                }

                private static IReadOnlyList<JoinTableReference> CollectJoins(
                    FromClause? fromClause)
                {
                    if (fromClause == null)
                        return Array.Empty<JoinTableReference>();

                    var joinVisitor = new JoinCollectorVisitor();
                    fromClause.Accept(joinVisitor);
                    return joinVisitor.Joins;
                }

                private void AnalyzeScopeParameterUsagesForQuery(
                    QuerySpecification query,
                    int scopeId)
                {
                    foreach (var element in query.SelectElements)
                    {
                        CollectParameterUsages(
                            scopeId,
                            element,
                            SqlAnalysisClause.Select);
                    }

                    CollectParameterUsages(
                        scopeId,
                        query.GroupByClause,
                        SqlAnalysisClause.GroupBy);

                    CollectParameterUsages(
                        scopeId,
                        query.OrderByClause,
                        SqlAnalysisClause.OrderBy);

                    CollectParameterUsages(
                        scopeId,
                        query.OffsetClause,
                        SqlAnalysisClause.OrderBy);

                    CollectParameterUsages(
                        scopeId,
                        query.TopRowFilter,
                        SqlAnalysisClause.Other);

                    CollectParameterUsages(
                        scopeId,
                        query.WindowClause,
                        SqlAnalysisClause.Other);

                    CollectFromSourceParameterUsages(
                        query.FromClause,
                        scopeId);
                }

                private void AnalyzeScopeParameterUsagesForDataModification(
                    UpdateDeleteSpecificationBase node,
                    IList<SetClause> setClauses,
                    int scopeId)
                {
                    foreach (var setClause in setClauses)
                    {
                        if (setClause is AssignmentSetClause assignment)
                        {
                            CollectParameterUsages(
                                scopeId,
                                assignment.NewValue,
                                SqlAnalysisClause.Set);
                        }
                        else if (setClause is FunctionCallSetClause functionCallSet)
                        {
                            var parameters =
                                functionCallSet.MutatorFunction?.Parameters;

                            if (parameters == null)
                                continue;

                            foreach (var parameter in parameters)
                            {
                                CollectParameterUsages(
                                    scopeId,
                                    parameter,
                                    SqlAnalysisClause.Set);
                            }
                        }
                    }

                    // A table-variable target (for example UPDATE @t ...) is
                    // also a variable reference in this scope.
                    CollectParameterUsages(
                        scopeId,
                        node.Target,
                        SqlAnalysisClause.Other);

                    CollectParameterUsages(
                        scopeId,
                        node.TopRowFilter,
                        SqlAnalysisClause.Other);

                    CollectFromSourceParameterUsages(
                        node.FromClause,
                        scopeId);
                }

                private void CollectFromSourceParameterUsages(
                    FromClause? fromClause,
                    int scopeId)
                {
                    if (fromClause == null)
                        return;

                    foreach (var tableReference in fromClause.TableReferences)
                    {
                        CollectTableReferenceSourceParameterUsages(
                            tableReference,
                            scopeId);
                    }
                }

                private void CollectTableReferenceSourceParameterUsages(
                    TableReference? tableReference,
                    int scopeId)
                {
                    switch (tableReference)
                    {
                        case null:
                            return;

                        case QualifiedJoin qualifiedJoin:
                            CollectTableReferenceSourceParameterUsages(
                                qualifiedJoin.FirstTableReference,
                                scopeId);
                            CollectTableReferenceSourceParameterUsages(
                                qualifiedJoin.SecondTableReference,
                                scopeId);
                            return;

                        case UnqualifiedJoin unqualifiedJoin:
                            CollectTableReferenceSourceParameterUsages(
                                unqualifiedJoin.FirstTableReference,
                                scopeId);
                            CollectTableReferenceSourceParameterUsages(
                                unqualifiedJoin.SecondTableReference,
                                scopeId);
                            return;

                        case JoinParenthesisTableReference parenthesis:
                            CollectTableReferenceSourceParameterUsages(
                                parenthesis.Join,
                                scopeId);
                            return;

                        case OdbcQualifiedJoinTableReference odbc:
                            CollectTableReferenceSourceParameterUsages(
                                odbc.TableReference,
                                scopeId);
                            return;

                        case QueryDerivedTable:
                            // Nested scope.
                            return;

                        default:
                            // Table-source expressions (table-valued function
                            // arguments, OPENJSON paths, PIVOT sources, etc.).
                            CollectParameterUsages(
                                scopeId,
                                tableReference,
                                SqlAnalysisClause.Other);
                            return;
                    }
                }

                private void CollectParameterUsages(
                    int scopeId,
                    TSqlFragment? fragment,
                    SqlAnalysisClause clause)
                {
                    if (fragment == null)
                        return;

                    fragment.Accept(new ParameterUsageCollectorVisitor(
                        _analysisModel,
                        scopeId,
                        clause));
                }

                private void AnalyzeQuery(
                    QuerySpecification query,
                    IReadOnlyCollection<string> outerAliases,
                    IReadOnlyCollection<string> rootAliases,
                    int scopeId,
                    IReadOnlyList<JoinTableReference> joins,
                    bool queryUsesDistinct,
                    bool queryUsesAggregates,
                    bool queryUsesTop)
                {
                    if (query.FromClause == null)
                        return;

                    AnalyzeFromClause(new FromClauseAnalysisContext
                    {
                        FromClause = query.FromClause,
                        Joins = joins,
                        SelectElements = query.SelectElements,
                        WhereClause = query.WhereClause,
                        GroupByClause = query.GroupByClause,
                        HavingClause = query.HavingClause,
                        OrderByClause = query.OrderByClause,
                        SetClauses = Array.Empty<SetClause>(),
                        OuterAliases = outerAliases,
                        RootAliases = rootAliases,
                        QueryUsesDistinct = queryUsesDistinct,
                        QueryUsesAggregates = queryUsesAggregates,
                        QueryUsesTop = queryUsesTop,
                        StatementKind = CurrentStatementKind,
                        DmlTarget = null,
                        ScopeId = scopeId
                    });
                }

                private void AnalyzeDataModification(
                    UpdateDeleteSpecificationBase node,
                    IList<SetClause> setClauses,
                    IReadOnlyCollection<string> outerAliases,
                    IReadOnlyCollection<string> rootAliases,
                    int scopeId,
                    IReadOnlyList<JoinTableReference> joins,
                    bool queryUsesTop)
                {
                    var statementKind = CurrentStatementKind;

                    if (statementKind is not (SqlStatementKind.Update or SqlStatementKind.Delete))
                    {
                        statementKind = node is UpdateSpecification
                            ? SqlStatementKind.Update
                            : SqlStatementKind.Delete;
                    }

                    var dmlTarget = ResolveDmlTarget(
                        node.Target,
                        node.FromClause);

                    var setClauseColumns = GetSetClauseColumns(
                        setClauses,
                        out var hasFunctionCallSetClauses,
                        out var hasUnresolvedSetClauseColumns);

                    if (hasFunctionCallSetClauses ||
                        hasUnresolvedSetClauseColumns)
                    {
                        _analysisModel.RecordScopePartial(scopeId);
                    }

                    var joinCountBefore = _joins.Count;

                    if (node.FromClause != null)
                    {
                        AnalyzeFromClause(new FromClauseAnalysisContext
                        {
                            FromClause = node.FromClause,
                            Joins = joins,
                            SelectElements = null,
                            WhereClause = node.WhereClause,
                            GroupByClause = null,
                            HavingClause = null,
                            OrderByClause = null,
                            SetClauses = setClauses,
                            OuterAliases = outerAliases,
                            RootAliases = rootAliases,
                            QueryUsesDistinct = false,
                            QueryUsesAggregates = false,
                            QueryUsesTop = queryUsesTop,
                            StatementKind = statementKind,
                            DmlTarget = dmlTarget,
                            ScopeId = scopeId
                        });
                    }

                    _dataModifications.Add(new SqlDataModificationInfo
                    {
                        ScopeId = scopeId,
                        StatementKind = statementKind,
                        TargetTableName = dmlTarget?.TableName,
                        TargetAlias = dmlTarget?.Alias,
                        TargetSourceKind =
                            dmlTarget?.SourceKind ?? SqlTableSourceKind.Unknown,
                        TargetIdentifiers = dmlTarget?.TargetIdentifiers
                            ?? Array.Empty<string>(),
                        IsTargetAliasResolved =
                            dmlTarget?.IsAliasResolved ?? false,
                        HasFromClause = node.FromClause != null,
                        HasWhereClause = node.WhereClause != null,
                        HasTopClause = node.TopRowFilter != null,
                        HasSetClause = setClauses.Count > 0,
                        SetClauseColumns = setClauseColumns,
                        HasFunctionCallSetClauses = hasFunctionCallSetClauses,
                        HasUnresolvedSetClauseColumns =
                            hasUnresolvedSetClauseColumns,
                        FromJoinCount = _joins.Count - joinCountBefore
                    });
                }

                private void AnalyzeFromClause(
                    FromClauseAnalysisContext context)
                {
                    var joins = context.Joins;

                    foreach (var join in joins)
                    {
                        string? alias;
                        bool isDerivedTable;
                        var isCorrelatedDerivedTable = false;
                        var tableSourceKind = SqlTableSourceKind.Unknown;

                        IReadOnlyList<string> referencedOuterAliases =
                            Array.Empty<string>();
                        IReadOnlyList<string> tableIdentifiers =
                            Array.Empty<string>();

                        string? tableName;
                        var correlationAnalysisPerformed = false;

                        switch (join.SecondTableReference)
                        {
                            case NamedTableReference table:
                                tableName = table.SchemaObject?.BaseIdentifier?.Value;
                                alias = table.Alias?.Value;
                                isDerivedTable = false;
                                tableSourceKind = SqlTableSourceKind.NamedTable;

                                tableIdentifiers = table.SchemaObject?.Identifiers
                                    ?.Select(x => x.Value)
                                    .ToArray()
                                    ?? Array.Empty<string>();

                                break;

                            case QueryDerivedTable derivedTable:
                                alias = derivedTable.Alias?.Value;
                                tableName = alias;
                                isDerivedTable = true;
                                tableSourceKind = SqlTableSourceKind.DerivedTable;

                                tableIdentifiers = !string.IsNullOrWhiteSpace(alias)
                                    ? new[] { alias }
                                    : Array.Empty<string>();

                                if (!string.IsNullOrWhiteSpace(alias))
                                {
                                    var dependencyResult =
                                        _derivedTableDependencyAnalyzer.Analyze(
                                            derivedTable,
                                            context.OuterAliases);

                                    isCorrelatedDerivedTable =
                                        dependencyResult.IsCorrelated;

                                    referencedOuterAliases =
                                        dependencyResult.ReferencedOuterAliases;

                                    correlationAnalysisPerformed = true;
                                }

                                break;

                            case TableReferenceWithAlias otherTable:
                                tableSourceKind =
                                    ScopeTableCollectorVisitor.GetSourceKind(
                                        otherTable);
                                alias = otherTable.Alias?.Value;
                                tableName =
                                    ScopeTableCollectorVisitor.GetTableName(
                                        otherTable,
                                        tableSourceKind,
                                        alias);
                                isDerivedTable =
                                    tableSourceKind == SqlTableSourceKind.DerivedTable;
                                tableIdentifiers =
                                    ScopeTableCollectorVisitor.GetTableIdentifiers(
                                        otherTable);

                                break;

                            default:
                                _analysisModel.RecordScopePartial(context.ScopeId);
                                continue;
                        }

                        if (string.IsNullOrWhiteSpace(tableName))
                        {
                            _analysisModel.RecordScopePartial(context.ScopeId);
                            continue;
                        }

                        var joinType = GetJoinType(join);

                        var isDmlTarget = context.DmlTarget?.Matches(
                            alias,
                            tableName,
                            tableIdentifiers) ?? false;

                        var ownJoinUsage = new ColumnUsageVisitor(
                            alias,
                            tableName,
                            context.RootAliases,
                            tableIdentifiers);

                        // SELECT
                        if (context.SelectElements != null)
                        {
                            ownJoinUsage.CurrentClause = JoinUsageClause.Select;

                            foreach (var selectElement in context.SelectElements)
                                AnalyzeFragment(selectElement, ownJoinUsage);
                        }

                        // WHERE
                        ownJoinUsage.CurrentClause = JoinUsageClause.Where;
                        AnalyzeFragment(context.WhereClause, ownJoinUsage);

                        // GROUP BY
                        ownJoinUsage.CurrentClause = JoinUsageClause.GroupBy;
                        AnalyzeFragment(context.GroupByClause, ownJoinUsage);

                        // HAVING
                        ownJoinUsage.CurrentClause = JoinUsageClause.Having;
                        AnalyzeFragment(context.HavingClause, ownJoinUsage);

                        // ORDER BY
                        ownJoinUsage.CurrentClause = JoinUsageClause.OrderBy;
                        AnalyzeFragment(context.OrderByClause, ownJoinUsage);

                        // UPDATE SET right-hand side expressions and
                        // function-call SET arguments. Assignment left-hand
                        // sides are not analyzed as JOIN usage.
                        foreach (var setClause in context.SetClauses)
                        {
                            ownJoinUsage.CurrentClause = JoinUsageClause.Set;

                            if (setClause is AssignmentSetClause assignment)
                            {
                                AnalyzeFragment(assignment.NewValue, ownJoinUsage);
                            }
                            else if (setClause is FunctionCallSetClause functionCallSet)
                            {
                                var parameters =
                                    functionCallSet.MutatorFunction?.Parameters;

                                if (parameters == null)
                                    continue;

                                foreach (var parameter in parameters)
                                {
                                    AnalyzeFragment(parameter, ownJoinUsage);
                                }
                            }
                        }

                        // Other JOIN conditions
                        foreach (var otherJoin in joins)
                        {
                            if (ReferenceEquals(join, otherJoin))
                                continue;

                            if (otherJoin is not QualifiedJoin qualifiedOtherJoin)
                                continue;

                            ownJoinUsage.CurrentClause = JoinUsageClause.OtherJoin;

                            AnalyzeFragment(
                                qualifiedOtherJoin.SearchCondition,
                                ownJoinUsage);
                        }

                        var qualifiedJoin = join as QualifiedJoin;

                        // The JOIN's own ON condition is excluded from usage flags,
                        // but unqualified columns there still make attribution
                        // ambiguous and must surface as a review signal.
                        if (qualifiedJoin?.SearchCondition != null)
                        {
                            ownJoinUsage.CurrentClause = JoinUsageClause.None;
                            AnalyzeFragment(
                                qualifiedJoin.SearchCondition,
                                ownJoinUsage);
                        }

                        var (joinAnalysisStatus, joinAnalysisConfidence) =
                            ResolveJoinAnalysisStatus(
                                ownJoinUsage.HasUnqualifiedColumnReferences,
                                context.StatementKind,
                                tableSourceKind,
                                isDerivedTable);

                        if (joinAnalysisStatus == SqlAnalysisStatus.Ambiguous)
                        {
                            _analysisModel.RecordScopeAmbiguity(
                                context.ScopeId);
                        }
                        else if (joinAnalysisStatus ==
                            SqlAnalysisStatus.PartiallyAnalyzed)
                        {
                            _analysisModel.RecordScopePartial(
                                context.ScopeId);
                        }
                        else if (joinAnalysisStatus ==
                            SqlAnalysisStatus.RequiresManualReview)
                        {
                            _analysisModel.RecordScopeRequiresManualReview(
                                context.ScopeId);
                        }

                        _joins.Add(new SqlJoinInfo
                        {
                            TableName = tableName,
                            TableIdentifiers = tableIdentifiers,
                            Alias = alias,
                            JoinType = joinType,
                            StatementKind = context.StatementKind,
                            ScopeId = context.ScopeId,
                            TableSourceKind = tableSourceKind,
                            AnalysisStatus = joinAnalysisStatus,
                            AnalysisConfidence = joinAnalysisConfidence,
                            IsDmlTarget = isDmlTarget,
                            DmlTargetTableName = context.DmlTarget?.TableName,
                            DmlTargetAlias = context.DmlTarget?.Alias,

                            IsUsedInSelect = ownJoinUsage.IsUsedInSelect,
                            IsUsedInWhere = ownJoinUsage.IsUsedInWhere,
                            IsUsedInOtherJoin = ownJoinUsage.IsUsedInOtherJoin,
                            IsUsedInGroupBy = ownJoinUsage.IsUsedInGroupBy,
                            IsUsedInHaving = ownJoinUsage.IsUsedInHaving,
                            IsUsedInOrderBy = ownJoinUsage.IsUsedInOrderBy,
                            IsUsedInSet = ownJoinUsage.IsUsedInSet,
                            HasUnqualifiedColumnReferences =
                                ownJoinUsage.HasUnqualifiedColumnReferences,
                            IsDerivedTable = isDerivedTable, 

                            IsCorrelatedDerivedTable = isCorrelatedDerivedTable,

                            ReferencedOuterAliases = referencedOuterAliases,

                            CorrelationAnalysisPerformed = correlationAnalysisPerformed,
                            HasJoinCondition =
                                qualifiedJoin?.SearchCondition != null,

                            CanMultiplyRows = joinType is
                                SqlJoinType.Inner or
                                SqlJoinType.Left or
                                SqlJoinType.Right or
                                SqlJoinType.Full or
                                SqlJoinType.Cross or
                                SqlJoinType.CrossApply or
                                SqlJoinType.OuterApply,

                            CanFilterLeftRows = joinType is
        SqlJoinType.Inner or
        SqlJoinType.Right or
        SqlJoinType.Cross or
        SqlJoinType.CrossApply,

                            QueryUsesDistinct = context.QueryUsesDistinct,

                            QueryUsesAggregates = context.QueryUsesAggregates,

                            QueryUsesTop = context.QueryUsesTop
                        });
                    }
                }

                private static (SqlAnalysisStatus Status, SqlAnalysisConfidence Confidence)
                    ResolveJoinAnalysisStatus(
                        bool hasUnqualifiedColumnReferences,
                        SqlStatementKind statementKind,
                        SqlTableSourceKind tableSourceKind,
                        bool isDerivedTable)
                {
                    if (hasUnqualifiedColumnReferences)
                        return (SqlAnalysisStatus.Ambiguous, SqlAnalysisConfidence.Low);

                    if (statementKind == SqlStatementKind.Merge)
                    {
                        return (
                            SqlAnalysisStatus.RequiresManualReview,
                            SqlAnalysisConfidence.Low);
                    }

                    if (tableSourceKind is not (
                            SqlTableSourceKind.NamedTable or
                            SqlTableSourceKind.DerivedTable))
                    {
                        return (
                            SqlAnalysisStatus.PartiallyAnalyzed,
                            SqlAnalysisConfidence.Medium);
                    }

                    if (isDerivedTable)
                    {
                        return (
                            SqlAnalysisStatus.PartiallyAnalyzed,
                            SqlAnalysisConfidence.Medium);
                    }

                    return (
                        SqlAnalysisStatus.FullyAnalyzed,
                        SqlAnalysisConfidence.High);
                }

                private static bool QueryUsesAggregateFunctions(
                    QuerySpecification query)
                {
                    var visitor = new AggregateFunctionDetectorVisitor();
                    query.Accept(visitor);
                    return visitor.Found;
                }

                private sealed class AggregateFunctionDetectorVisitor
                    : TSqlFragmentVisitor
                {
                    private int _scopeDepth;

                    public bool Found { get; private set; }

                    public override void ExplicitVisit(QuerySpecification node)
                    {
                        // Skip nested query scopes; their aggregates belong to
                        // the child scope.
                        if (_scopeDepth > 0)
                            return;

                        _scopeDepth++;
                        base.ExplicitVisit(node);
                        _scopeDepth--;
                    }

                    public override void ExplicitVisit(FunctionCall node)
                    {
                        // Windowed functions (OVER (...)) are window functions,
                        // not query-level aggregates.
                        if (!Found &&
                            node.OverClause == null &&
                            node.FunctionName != null &&
                            AggregateFunctionNames.Contains(
                                node.FunctionName.Value))
                        {
                            Found = true;
                        }

                        base.ExplicitVisit(node);
                    }
                }

                private static void AnalyzeFragment(
                    TSqlFragment? fragment,
                    ColumnUsageVisitor visitor)
                {
                    if (fragment == null)
                        return;

                    fragment.Accept(visitor);
                }

                private static IReadOnlyList<string> GetSetClauseColumns(
                    IList<SetClause> setClauses,
                    out bool hasFunctionCallSetClauses,
                    out bool hasUnresolvedSetClauseColumns)
                {
                    var columns = new List<string>();
                    hasFunctionCallSetClauses = false;
                    hasUnresolvedSetClauseColumns = false;

                    foreach (var setClause in setClauses)
                    {
                        if (setClause is AssignmentSetClause assignment)
                        {
                            var identifiers = assignment.Column
                                ?.MultiPartIdentifier
                                ?.Identifiers;

                            if (identifiers == null || identifiers.Count == 0)
                                continue;

                            columns.Add(string.Join(
                                ".",
                                identifiers.Select(x => x.Value)));
                        }
                        else if (setClause is FunctionCallSetClause functionCallSet)
                        {
                            hasFunctionCallSetClauses = true;

                            var callTarget = functionCallSet.MutatorFunction?.CallTarget;

                            if (callTarget is not MultiPartIdentifierCallTarget
                                multiPartTarget)
                            {
                                hasUnresolvedSetClauseColumns = true;
                                continue;
                            }

                            var identifiers = multiPartTarget
                                .MultiPartIdentifier
                                ?.Identifiers;

                            if (identifiers == null || identifiers.Count == 0)
                            {
                                hasUnresolvedSetClauseColumns = true;
                                continue;
                            }

                            columns.Add(string.Join(
                                ".",
                                identifiers.Select(x => x.Value)));
                        }
                    }

                    return columns;
                }

                private static DmlTargetContext? ResolveDmlTarget(
                    TableReference? target,
                    FromClause? fromClause)
                {
                    if (target is VariableTableReference variableTarget)
                    {
                        var variableName = variableTarget.Variable?.Name;

                        if (string.IsNullOrWhiteSpace(variableName))
                            return null;

                        return new DmlTargetContext
                        {
                            TableName = variableName,
                            Alias = variableTarget.Alias?.Value,
                            TargetIdentifiers = new[] { variableName! },
                            ResolvedTableIdentifiers = new[] { variableName! },
                            IsAliasResolved = false,
                            SourceKind = SqlTableSourceKind.TableVariable
                        };
                    }

                    if (target is not NamedTableReference namedTable)
                        return null;

                    var targetIdentifiers = namedTable.SchemaObject?.Identifiers
                        ?.Select(x => x.Value)
                        .ToArray()
                        ?? Array.Empty<string>();

                    if (targetIdentifiers.Length == 0)
                        return null;

                    var tableName = namedTable.SchemaObject
                        ?.BaseIdentifier
                        ?.Value;

                    var alias = namedTable.Alias?.Value;

                    var resolvedIdentifiers = targetIdentifiers;
                    var isAliasResolved = false;

                    if (alias == null &&
                        targetIdentifiers.Length == 1 &&
                        fromClause != null)
                    {
                        var aliasName = targetIdentifiers[0];

                        var fromTable = FindNamedTableByAlias(
                            fromClause,
                            aliasName);

                        if (fromTable?.SchemaObject != null)
                        {
                            tableName = fromTable.SchemaObject
                                .BaseIdentifier
                                ?.Value;

                            alias = aliasName;

                            resolvedIdentifiers =
                                fromTable.SchemaObject.Identifiers
                                    ?.Select(x => x.Value)
                                    .ToArray()
                                ?? targetIdentifiers;

                            isAliasResolved = true;
                        }
                    }

                    return new DmlTargetContext
                    {
                        TableName = tableName,
                        Alias = alias,
                        TargetIdentifiers = targetIdentifiers,
                        ResolvedTableIdentifiers = resolvedIdentifiers,
                        IsAliasResolved = isAliasResolved,
                        SourceKind = SqlTableSourceKind.NamedTable
                    };
                }

                private static NamedTableReference? FindNamedTableByAlias(
                    FromClause fromClause,
                    string alias)
                {
                    var collector = new NamedTableReferenceCollectorVisitor();

                    fromClause.Accept(collector);

                    return collector.Tables.FirstOrDefault(x =>
                        string.Equals(
                            x.Alias?.Value,
                            alias,
                            StringComparison.OrdinalIgnoreCase));
                }

                private static void AddTargetExposedNames(
                    TableReference? target,
                    HashSet<string> names)
                {
                    if (target is NamedTableReference namedTarget)
                    {
                        AddExposedNames(namedTarget, names);
                        return;
                    }

                    if (target is not VariableTableReference variableTarget)
                        return;

                    var alias = variableTarget.Alias?.Value;

                    if (!string.IsNullOrWhiteSpace(alias))
                    {
                        names.Add(alias);
                        return;
                    }

                    if (!string.IsNullOrWhiteSpace(variableTarget.Variable?.Name))
                        names.Add(variableTarget.Variable!.Name);
                }

                private static void AddExposedNames(
                    NamedTableReference table,
                    HashSet<string> names)
                {
                    var alias = table.Alias?.Value;

                    if (!string.IsNullOrWhiteSpace(alias))
                    {
                        names.Add(alias);
                        return;
                    }

                    var identifiers = table.SchemaObject?.Identifiers;

                    if (identifiers == null || identifiers.Count == 0)
                        return;

                    names.Add(identifiers[^1].Value);

                    if (identifiers.Count > 1)
                    {
                        names.Add(string.Join(
                            ".",
                            identifiers.Select(x => x.Value)));
                    }
                }


                /// <summary>
                /// Gets the normalized JOIN type.
                /// </summary>
                /// <param name="join">The JOIN table reference.</param>
                /// <returns>The normalized JOIN type.</returns>
                private static SqlJoinType GetJoinType(JoinTableReference join)
                {
                    return join switch
                    {
                        QualifiedJoin qualifiedJoin => qualifiedJoin.QualifiedJoinType switch
                        {
                            QualifiedJoinType.Inner => SqlJoinType.Inner,
                            QualifiedJoinType.LeftOuter => SqlJoinType.Left,
                            QualifiedJoinType.RightOuter => SqlJoinType.Right,
                            QualifiedJoinType.FullOuter => SqlJoinType.Full,
                            _ => SqlJoinType.Unknown
                        },

                        UnqualifiedJoin unqualifiedJoin => unqualifiedJoin.UnqualifiedJoinType switch
                        {
                            UnqualifiedJoinType.CrossJoin => SqlJoinType.Cross,
                            UnqualifiedJoinType.CrossApply => SqlJoinType.CrossApply,
                            UnqualifiedJoinType.OuterApply => SqlJoinType.OuterApply,
                            _ => SqlJoinType.Unknown
                        },

                        _ => SqlJoinType.Unknown
                    };
                }

                private sealed class FromClauseAnalysisContext
                {
                    public required FromClause FromClause { get; init; }

                    public IReadOnlyList<JoinTableReference> Joins { get; init; }
                        = Array.Empty<JoinTableReference>();

                    public IList<SelectElement>? SelectElements { get; init; }

                    public WhereClause? WhereClause { get; init; }

                    public GroupByClause? GroupByClause { get; init; }

                    public HavingClause? HavingClause { get; init; }

                    public OrderByClause? OrderByClause { get; init; }

                    public IList<SetClause> SetClauses { get; init; }
                        = Array.Empty<SetClause>();

                    public required IReadOnlyCollection<string> OuterAliases { get; init; }

                    public required IReadOnlyCollection<string> RootAliases { get; init; }

                    public bool QueryUsesDistinct { get; init; }

                    public bool QueryUsesAggregates { get; init; }

                    public bool QueryUsesTop { get; init; }

                    public SqlStatementKind StatementKind { get; init; }
                        = SqlStatementKind.Unknown;

                    public DmlTargetContext? DmlTarget { get; init; }

                    public int ScopeId { get; init; }
                }

                private sealed class DmlTargetContext
                {
                    public string? TableName { get; init; }

                    public string? Alias { get; init; }

                    public IReadOnlyList<string> TargetIdentifiers { get; init; }
                        = Array.Empty<string>();

                    public IReadOnlyList<string> ResolvedTableIdentifiers { get; init; }
                        = Array.Empty<string>();

                    public bool IsAliasResolved { get; init; }

                    public SqlTableSourceKind SourceKind { get; init; }
                        = SqlTableSourceKind.Unknown;

                    public bool Matches(
                        string? joinAlias,
                        string joinTableName,
                        IReadOnlyList<string> joinTableIdentifiers)
                    {
                        if (!string.IsNullOrWhiteSpace(Alias))
                        {
                            // An explicit or FROM-resolved target alias is
                            // exposed by that alias only. An unaliased JOIN
                            // whose table name happens to equal the target
                            // alias is a different source.
                            return !string.IsNullOrWhiteSpace(joinAlias) &&
                                   string.Equals(
                                       Alias,
                                       joinAlias,
                                       StringComparison.OrdinalIgnoreCase);
                        }

                        // A target written as a table name is exposed by an
                        // unaliased JOIN only. Aliased JOINs remain reviewable
                        // through the UPDATE/DELETE manual-review rule.
                        if (!string.IsNullOrWhiteSpace(joinAlias))
                            return false;

                        if (MatchesSinglePart(
                                TargetIdentifiers,
                                joinTableName) ||
                            MatchesSinglePart(
                                ResolvedTableIdentifiers,
                                joinTableName))
                        {
                            return true;
                        }

                        return IdentifiersMatchSuffix(
                                   TargetIdentifiers,
                                   joinTableIdentifiers) ||
                               IdentifiersMatchSuffix(
                                   ResolvedTableIdentifiers,
                                   joinTableIdentifiers);
                    }

                    private static bool MatchesSinglePart(
                        IReadOnlyList<string> identifiers,
                        string joinTableName)
                    {
                        return identifiers.Count == 1 &&
                               string.Equals(
                                   identifiers[0],
                                   joinTableName,
                                   StringComparison.OrdinalIgnoreCase);
                    }

                    private static bool IdentifiersMatchSuffix(
                        IReadOnlyList<string> declared,
                        IReadOnlyList<string> reference)
                    {
                        if (declared.Count == 0 || reference.Count == 0)
                            return false;

                        if (declared.Count < reference.Count)
                            return false;

                        var offset = declared.Count - reference.Count;

                        for (var i = 0; i < reference.Count; i++)
                        {
                            if (!string.Equals(
                                    declared[offset + i],
                                    reference[i],
                                    StringComparison.OrdinalIgnoreCase))
                            {
                                return false;
                            }
                        }

                        return true;
                    }
                }
            }


        /// <summary>
        /// Collects qualified and unqualified JOIN table references.
        /// </summary>
        private sealed class JoinCollectorVisitor : TSqlFragmentVisitor
        {
            /// <summary>
            /// Gets the collected JOIN references.
            /// </summary>
            public List<JoinTableReference> Joins { get; } = new();

            /// <summary>
            /// Visits a qualified JOIN.
            /// </summary>
            /// <param name="node">The qualified JOIN node.</param>
            public override void ExplicitVisit(QualifiedJoin node)
            {
                Joins.Add(node);
                base.ExplicitVisit(node);
            }

            /// <summary>
            /// Visits an unqualified JOIN.
            /// </summary>
            /// <param name="node">The unqualified JOIN node.</param>
            public override void ExplicitVisit(UnqualifiedJoin node)
            {
                Joins.Add(node);
                base.ExplicitVisit(node);
            }

            /// <summary>
            /// Stops traversal when entering a derived table.
            /// Its joins are analyzed in its own query scope.
            /// </summary>
            /// <param name="node">The derived table node.</param>
            public override void ExplicitVisit(QueryDerivedTable node)
            {
                // Do not traverse the inner query.
            }

            /// <summary>
            /// Stops traversal when entering a nested query specification.
            /// </summary>
            /// <param name="node">The nested query specification.</param>
            public override void ExplicitVisit(QuerySpecification node)
            {
                // Do not traverse a nested query.
            }
        }

        /// <summary>
        /// Collects named table references from a FROM clause without entering
        /// derived-table or nested-query scopes.
        /// </summary>
        private sealed class NamedTableReferenceCollectorVisitor
            : TSqlFragmentVisitor
        {
            /// <summary>
            /// Gets the collected named table references.
            /// </summary>
            public List<NamedTableReference> Tables { get; } = new();

            /// <summary>
            /// Visits a named table reference.
            /// </summary>
            /// <param name="node">The named table reference.</param>
            public override void ExplicitVisit(NamedTableReference node)
            {
                Tables.Add(node);
                base.ExplicitVisit(node);
            }

            /// <summary>
            /// Stops traversal when entering a derived table.
            /// </summary>
            /// <param name="node">The derived table node.</param>
            public override void ExplicitVisit(QueryDerivedTable node)
            {
                // Do not traverse the inner query.
            }

            /// <summary>
            /// Stops traversal when entering a nested query specification.
            /// </summary>
            /// <param name="node">The nested query specification.</param>
            public override void ExplicitVisit(QuerySpecification node)
            {
                // Do not traverse a nested query.
            }
        }

        private sealed class ColumnUsageVisitor : TSqlFragmentVisitor
        {
            private readonly string? _alias;
            private readonly string _tableName;
            private readonly IReadOnlyList<string> _tableIdentifiers;

            private readonly Stack<HashSet<string>> _localAliasScopes = new();

            public bool IsUsedInSelect { get; set; }
            public bool IsUsedInWhere { get; private set; }
            public bool IsUsedInOtherJoin { get; private set; }
            public bool IsUsedInGroupBy { get; private set; }
            public bool IsUsedInHaving { get; private set; }
            public bool IsUsedInOrderBy { get; private set; }
            public bool IsUsedInSet { get; private set; }
            public bool HasUnqualifiedColumnReferences { get; private set; }

            private readonly HashSet<string> _rootAliases;

            public ColumnUsageVisitor(
     string? alias,
     string tableName,
     IReadOnlyCollection<string> rootAliases,
     IReadOnlyList<string> tableIdentifiers)
            {
                _alias = alias;
                _tableName = tableName;
                _tableIdentifiers = tableIdentifiers;

                _rootAliases = new HashSet<string>(
                    rootAliases,
                    StringComparer.OrdinalIgnoreCase);
            }

            public override void ExplicitVisit(QuerySpecification node)
            {
                var aliasCollector = new SqlTableAliasCollectorVisitor();
                node.FromClause?.Accept(aliasCollector);

                var localAliases = new HashSet<string>(
                    aliasCollector.Aliases,
                    StringComparer.OrdinalIgnoreCase);

                _localAliasScopes.Push(localAliases);

                try
                {
                    base.ExplicitVisit(node);
                }
                finally
                {
                    _localAliasScopes.Pop();
                }
            }
            public override void ExplicitVisit(ColumnReferenceExpression node)
            {
                var identifiers = node.MultiPartIdentifier?.Identifiers;

                if (identifiers == null || identifiers.Count == 0)
                    return;

                if (identifiers.Count == 1)
                {
                    if (node.ColumnType == ColumnType.Regular)
                    {
                        HasUnqualifiedColumnReferences = true;
                    }

                    return;
                }

                // All identifiers except the last one represent
                // the table qualifier.
                var qualifierParts = identifiers
                    .Take(identifiers.Count - 1)
                    .Select(x => x.Value)
                    .ToArray();

                var qualifier = string.Join(".", qualifierParts);

                if (!IsMatchingTable(qualifierParts))
                    return;

                if (!IsVisibleAsTarget(qualifier))
                    return;

                if (CurrentClause == JoinUsageClause.Where)
                    IsUsedInWhere = true;
                else if (CurrentClause == JoinUsageClause.OtherJoin)
                    IsUsedInOtherJoin = true;
                else if (CurrentClause == JoinUsageClause.GroupBy)
                    IsUsedInGroupBy = true;
                else if (CurrentClause == JoinUsageClause.Having)
                    IsUsedInHaving = true;
                else if (CurrentClause == JoinUsageClause.OrderBy)
                    IsUsedInOrderBy = true;
                else if (CurrentClause == JoinUsageClause.Set)
                    IsUsedInSet = true;
                else if (CurrentClause == JoinUsageClause.Select)
                    IsUsedInSelect = true;

                base.ExplicitVisit(node);
            }

            public override void ExplicitVisit(SelectStarExpression node)
            {
                var identifiers = node.Qualifier?.Identifiers;

                if (identifiers == null || identifiers.Count == 0)
                {
                    // An unqualified SELECT * only references tables
                    // in the current query scope.
                    if (_localAliasScopes.Count == 0)
                        IsUsedInSelect = true;

                    return;
                }

                var qualifierParts = identifiers
                    .Select(x => x.Value)
                    .ToArray();

                var qualifier = string.Join(".", qualifierParts);

                if (IsMatchingTable(qualifierParts) &&
                    IsVisibleAsTarget(qualifier))
                {
                    IsUsedInSelect = true;
                }

                base.ExplicitVisit(node);
            }

            public JoinUsageClause CurrentClause { get; set; }

            private bool IsVisibleAsTarget(string qualifier)
            {
                // Check nested scopes first.
                foreach (var scope in _localAliasScopes)
                {
                    if (scope.Contains(qualifier))
                        return false;
                }

                // The alias was not shadowed by a nested query.
                // Check whether it belongs to the root query.
                return _rootAliases.Contains(qualifier);
            }

            private bool IsMatchingTable(
                IReadOnlyList<string> qualifierParts)
            {
                if (qualifierParts.Count == 0)
                    return false;

                // When an explicit alias is present, T-SQL requires
                // references to use that alias. Matching the base table name
                // as well could attribute a reference to another table that
                // shares the same base name to this JOIN.
                if (!string.IsNullOrWhiteSpace(_alias))
                {
                    return qualifierParts.Count == 1 &&
                           string.Equals(
                               qualifierParts[0],
                               _alias,
                               StringComparison.OrdinalIgnoreCase);
                }

                // Single-part references can refer to an unaliased table
                // by its base name.
                if (qualifierParts.Count == 1)
                {
                    return string.Equals(
                        qualifierParts[0],
                        _tableName,
                        StringComparison.OrdinalIgnoreCase);
                }

                // Schema-qualified references must match the corresponding
                // suffix of the declared table identifiers.
                if (_tableIdentifiers.Count < qualifierParts.Count)
                    return false;

                var offset = _tableIdentifiers.Count - qualifierParts.Count;

                for (var i = 0; i < qualifierParts.Count; i++)
                {
                    if (!string.Equals(
                            qualifierParts[i],
                            _tableIdentifiers[offset + i],
                            StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }
                }

                return true;
            }
        }

        private enum JoinUsageClause
        {
            None,
            Select,
            Where,
            OtherJoin,
            GroupBy,
            Having,
            OrderBy,
            Set
        }
    }
}
