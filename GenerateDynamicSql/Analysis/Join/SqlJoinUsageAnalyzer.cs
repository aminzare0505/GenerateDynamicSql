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
                Joins = visitor.Joins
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
                private readonly Stack<HashSet<string>> _aliasScopes = new();
                private readonly SqlDerivedTableDependencyAnalyzer
                    _derivedTableDependencyAnalyzer = new();

                public IReadOnlyList<SqlJoinInfo> Joins => _joins;

                public override void ExplicitVisit(QuerySpecification node)
                {
                    var aliasCollector = new SqlTableAliasCollectorVisitor();

                    node.FromClause?.Accept(aliasCollector);

                    var localAliases = new HashSet<string>(
                        aliasCollector.Aliases,
                        StringComparer.OrdinalIgnoreCase);

                    var visibleAliases = new HashSet<string>(
                        _aliasScopes.SelectMany(scope => scope),
                        StringComparer.OrdinalIgnoreCase);

                    visibleAliases.UnionWith(localAliases);

                    _aliasScopes.Push(localAliases);

                    try
                    {
                        AnalyzeQuery(node, visibleAliases, localAliases);

                        base.ExplicitVisit(node);
                    }
                    finally
                    {
                        _aliasScopes.Pop();
                    }
                }

                private void AnalyzeQuery(
                    QuerySpecification query,
                    IReadOnlyCollection<string> outerAliases,
                    IReadOnlyCollection<string> rootAliases)
                {
                    if (query.FromClause == null)
                        return;

                    var joinVisitor = new JoinCollectorVisitor();
                    query.FromClause.Accept(joinVisitor);

                    var joins = joinVisitor.Joins;

                    var queryUsesDistinct =
                        query.UniqueRowFilter == UniqueRowFilter.Distinct;
                    var queryUsesAggregates = QueryUsesAggregateFunctions(query);
                    var queryUsesTop = query.TopRowFilter != null;

                    foreach (var join in joins)
                    {
                        string? alias;
                        bool isDerivedTable;
                        var isCorrelatedDerivedTable = false;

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

                                tableIdentifiers = table.SchemaObject?.Identifiers
                                    ?.Select(x => x.Value)
                                    .ToArray()
                                    ?? Array.Empty<string>();

                                break;

                            case QueryDerivedTable derivedTable:
                                alias = derivedTable.Alias?.Value;
                                tableName = alias;
                                isDerivedTable = true;

                                tableIdentifiers = !string.IsNullOrWhiteSpace(alias)
                                    ? new[] { alias }
                                    : Array.Empty<string>();

                                if (!string.IsNullOrWhiteSpace(alias))
                                {
                                    var dependencyResult =
                                        _derivedTableDependencyAnalyzer.Analyze(
                                            derivedTable,
                                            outerAliases);

                                    isCorrelatedDerivedTable =
                                        dependencyResult.IsCorrelated;

                                    referencedOuterAliases =
                                        dependencyResult.ReferencedOuterAliases;

                                    correlationAnalysisPerformed = true;
                                }

                                break;

                            default:
                                continue;
                        }

                        if (string.IsNullOrWhiteSpace(tableName))
                            continue;

                        var joinType = GetJoinType(join);

                        var ownJoinUsage = new ColumnUsageVisitor(
                            alias,
                            tableName,
                            rootAliases,
                            tableIdentifiers);
                        // SELECT
                        ownJoinUsage.CurrentClause = JoinUsageClause.Select;
                        AnalyzeSelect(query, ownJoinUsage);

                        // WHERE
                        ownJoinUsage.CurrentClause = JoinUsageClause.Where;
                        AnalyzeFragment(query.WhereClause, ownJoinUsage);

                        // GROUP BY
                        ownJoinUsage.CurrentClause = JoinUsageClause.GroupBy;
                        AnalyzeFragment(query.GroupByClause, ownJoinUsage);

                        // HAVING
                        ownJoinUsage.CurrentClause = JoinUsageClause.Having;
                        AnalyzeFragment(query.HavingClause, ownJoinUsage);

                        // ORDER BY
                        ownJoinUsage.CurrentClause = JoinUsageClause.OrderBy;
                        AnalyzeFragment(query.OrderByClause, ownJoinUsage);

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

                        _joins.Add(new SqlJoinInfo
                        {
                            TableName = tableName,
                            Alias = alias,
                            JoinType = joinType,

                            IsUsedInSelect = ownJoinUsage.IsUsedInSelect,
                            IsUsedInWhere = ownJoinUsage.IsUsedInWhere,
                            IsUsedInOtherJoin = ownJoinUsage.IsUsedInOtherJoin,
                            IsUsedInGroupBy = ownJoinUsage.IsUsedInGroupBy,
                            IsUsedInHaving = ownJoinUsage.IsUsedInHaving,
                            IsUsedInOrderBy = ownJoinUsage.IsUsedInOrderBy,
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

                            QueryUsesDistinct = queryUsesDistinct,

                            QueryUsesAggregates = queryUsesAggregates,

                            QueryUsesTop = queryUsesTop
                        });
                    }
                }

                private static bool QueryUsesAggregateFunctions(
                    QuerySpecification query)
                {
                    return query.SelectElements
                        .OfType<SelectScalarExpression>()
                        .Any(x =>
                            x.Expression is FunctionCall function &&
                            function.FunctionName is not null &&
                            AggregateFunctionNames.Contains(
                                function.FunctionName.Value));
                }

                private static void AnalyzeSelect(
                    QuerySpecification query,
                    ColumnUsageVisitor visitor)
                {
                    foreach (var selectElement in query.SelectElements)
                        AnalyzeFragment(selectElement, visitor); 
                }

                private static void AnalyzeFragment(
                    TSqlFragment? fragment,
                    ColumnUsageVisitor visitor)
                {
                    if (fragment == null)
                        return;

                    fragment.Accept(visitor);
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

                if (identifiers == null || identifiers.Count < 2)
                    return;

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
            OrderBy
        }
    }
}
