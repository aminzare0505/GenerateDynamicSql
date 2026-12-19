using System;
using System.Collections.Generic;
using System.Linq;
using GenerateDynamicSql.Models.Join;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace GenerateDynamicSql.Analysis.Join
{
    /// <summary>
    /// Converts a boolean expression tree into predicate and fragment metadata
    /// while the surrounding query scope is analyzed.
    /// </summary>
    internal sealed class SqlPredicateAnalyzer
    {
        private readonly SqlAnalysisModelCollector _collector;
        private readonly int _scopeId;

        public SqlPredicateAnalyzer(
            SqlAnalysisModelCollector collector,
            int scopeId)
        {
            _collector = collector;
            _scopeId = scopeId;
        }

        public int Analyze(
            BooleanExpression expression,
            SqlAnalysisClause clause)
        {
            return Visit(
                expression,
                parentPredicateId: null,
                clause,
                isNegatedContext: false);
        }

        private int Visit(
            BooleanExpression expression,
            int? parentPredicateId,
            SqlAnalysisClause clause,
            bool isNegatedContext)
        {
            if (expression is BooleanParenthesisExpression parenthesis &&
                parenthesis.Expression != null)
            {
                return Visit(
                    parenthesis.Expression,
                    parentPredicateId,
                    clause,
                    isNegatedContext);
            }

            if (expression is BooleanBinaryExpression binary)
            {
                var references = FragmentReferenceCollector.Collect(binary);
                var optionalParameters = isNegatedContext
                    ? Array.Empty<string>()
                    : GetOptionalParameters(binary);

                var predicateId = _collector.AddPredicate(
                    _scopeId,
                    parentPredicateId,
                    SqlPredicateType.LogicalGroup,
                    binary.BinaryExpressionType ==
                        BooleanBinaryExpressionType.And
                        ? SqlLogicalOperator.And
                        : SqlLogicalOperator.Or,
                    isNegated: false,
                    binary,
                    clause,
                    references.Columns,
                    references.Parameters,
                    parameterReferences: null,
                    references.HasUnqualifiedColumnReferences,
                    optionalParameters,
                    ResolveStatus(references),
                    ResolveConfidence(references));

                if (binary.FirstExpression != null)
                {
                    Visit(
                        binary.FirstExpression,
                        predicateId,
                        clause,
                        isNegatedContext);
                }

                if (binary.SecondExpression != null)
                {
                    Visit(
                        binary.SecondExpression,
                        predicateId,
                        clause,
                        isNegatedContext);
                }

                return predicateId;
            }

            if (expression is BooleanNotExpression notExpression &&
                notExpression.Expression != null)
            {
                var references = FragmentReferenceCollector.Collect(notExpression);

                var predicateId = _collector.AddPredicate(
                    _scopeId,
                    parentPredicateId,
                    SqlPredicateType.LogicalGroup,
                    SqlLogicalOperator.Not,
                    isNegated: true,
                    notExpression,
                    clause,
                    references.Columns,
                    references.Parameters,
                    parameterReferences: null,
                    references.HasUnqualifiedColumnReferences,
                    Array.Empty<string>(),
                    ResolveStatus(references),
                    ResolveConfidence(references));

                Visit(
                    notExpression.Expression,
                    predicateId,
                    clause,
                    isNegatedContext: true);

                return predicateId;
            }

            var leafReferences = FragmentReferenceCollector.Collect(expression);
            var predicateType = GetPredicateType(expression);

            return _collector.AddPredicate(
                _scopeId,
                parentPredicateId,
                predicateType,
                SqlLogicalOperator.None,
                isNegated: false,
                expression,
                clause,
                leafReferences.Columns,
                leafReferences.Parameters,
                leafReferences.ParameterReferences,
                leafReferences.HasUnqualifiedColumnReferences,
                Array.Empty<string>(),
                ResolveStatus(leafReferences, predicateType),
                ResolveConfidence(leafReferences, predicateType));
        }

        private static SqlPredicateType GetPredicateType(
            BooleanExpression expression)
        {
            return expression switch
            {
                BooleanComparisonExpression => SqlPredicateType.Comparison,
                BooleanIsNullExpression => SqlPredicateType.IsNull,
                LikePredicate => SqlPredicateType.Like,
                InPredicate => SqlPredicateType.In,
                ExistsPredicate => SqlPredicateType.Exists,
                SubqueryComparisonPredicate => SqlPredicateType.SubqueryComparison,
                BooleanTernaryExpression => SqlPredicateType.Between,
                FullTextPredicate => SqlPredicateType.FullText,
                _ => SqlPredicateType.Other
            };
        }

        private static SqlAnalysisStatus ResolveStatus(
            FragmentReferences references,
            SqlPredicateType predicateType = SqlPredicateType.LogicalGroup)
        {
            if (references.HasUnqualifiedColumnReferences)
                return SqlAnalysisStatus.Ambiguous;

            if (predicateType == SqlPredicateType.Other)
                return SqlAnalysisStatus.RequiresManualReview;

            if (references.ContainsSubquery)
                return SqlAnalysisStatus.PartiallyAnalyzed;

            return SqlAnalysisStatus.FullyAnalyzed;
        }

        private static SqlAnalysisConfidence ResolveConfidence(
            FragmentReferences references,
            SqlPredicateType predicateType = SqlPredicateType.LogicalGroup)
        {
            if (references.HasUnqualifiedColumnReferences)
                return SqlAnalysisConfidence.Low;

            if (predicateType == SqlPredicateType.Other)
                return SqlAnalysisConfidence.Low;

            if (references.ContainsSubquery)
                return SqlAnalysisConfidence.Medium;

            return SqlAnalysisConfidence.High;
        }

        /// <summary>
        /// Returns the parameters that the recognized optional-predicate pattern
        /// can make optional. Only the parameter used by the direct
        /// <c>@parameter IS NULL</c> side of an OR group qualifies; unrelated
        /// parameters referenced by the other side are not optional.
        /// </summary>
        private static IReadOnlyCollection<string> GetOptionalParameters(
            BooleanExpression expression)
        {
            if (expression is not BooleanBinaryExpression binary ||
                binary.BinaryExpressionType != BooleanBinaryExpressionType.Or ||
                binary.FirstExpression == null ||
                binary.SecondExpression == null)
            {
                return Array.Empty<string>();
            }

            var firstParameters =
                CollectDirectParameterNames(binary.FirstExpression);
            var secondParameters =
                CollectDirectParameterNames(binary.SecondExpression);

            if (firstParameters.Count == 0 || secondParameters.Count == 0)
                return Array.Empty<string>();

            var shared = firstParameters
                .Intersect(secondParameters, StringComparer.OrdinalIgnoreCase)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            if (shared.Count == 0)
                return Array.Empty<string>();

            var optional = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);

            CollectNullCheckParameterNames(
                binary.FirstExpression,
                shared,
                optional);
            CollectNullCheckParameterNames(
                binary.SecondExpression,
                shared,
                optional);

            return optional.ToList();
        }

        private static void CollectNullCheckParameterNames(
            BooleanExpression expression,
            HashSet<string> sharedParameterNames,
            HashSet<string> optionalParameterNames)
        {
            while (expression is BooleanParenthesisExpression parenthesis &&
                   parenthesis.Expression != null)
            {
                expression = parenthesis.Expression;
            }

            if (expression is not BooleanIsNullExpression isNull ||
                isNull.IsNot ||
                isNull.Expression is not VariableReference variable ||
                string.IsNullOrWhiteSpace(variable.Name) ||
                !sharedParameterNames.Contains(variable.Name))
            {
                return;
            }

            optionalParameterNames.Add(variable.Name);
        }

        private static HashSet<string> CollectDirectParameterNames(
            BooleanExpression expression)
        {
            var visitor = new DirectParameterNameVisitor();
            expression.Accept(visitor);
            return visitor.Names;
        }

        private sealed class DirectParameterNameVisitor : TSqlFragmentVisitor
        {
            public HashSet<string> Names { get; } =
                new(StringComparer.OrdinalIgnoreCase);

            public override void ExplicitVisit(QuerySpecification node)
            {
            }

            public override void ExplicitVisit(QueryDerivedTable node)
            {
            }

            public override void ExplicitVisit(ScalarSubquery node)
            {
            }

            public override void ExplicitVisit(VariableReference node)
            {
                if (!string.IsNullOrWhiteSpace(node.Name))
                    Names.Add(node.Name);

                base.ExplicitVisit(node);
            }
        }
    }

    /// <summary>
    /// Collects the columns, parameters, and nested-scope indicator of one
    /// fragment without descending into nested query scopes.
    /// </summary>
    internal sealed class FragmentReferences
    {
        public required IReadOnlyList<string> Columns { get; init; }

        public required IReadOnlyList<string> Parameters { get; init; }

        public required IReadOnlyList<VariableReference> ParameterReferences
        { get; init; }

        public bool HasUnqualifiedColumnReferences { get; init; }

        public bool ContainsSubquery { get; init; }
    }

    internal sealed class FragmentReferenceCollector : TSqlFragmentVisitor
    {
        private readonly List<string> _columns = new();
        private readonly List<string> _parameters = new();
        private readonly List<VariableReference> _parameterReferences = new();

        private FragmentReferenceCollector()
        {
        }

        internal static FragmentReferences Collect(TSqlFragment fragment)
        {
            var collector = new FragmentReferenceCollector();
            fragment.Accept(collector);

            return new FragmentReferences
            {
                Columns = collector._columns
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList(),
                Parameters = collector._parameters
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList(),
                ParameterReferences = collector._parameterReferences,
                HasUnqualifiedColumnReferences =
                    collector.HasUnqualifiedColumnReferences,
                ContainsSubquery = collector.ContainsSubquery
            };
        }

        public bool HasUnqualifiedColumnReferences { get; private set; }

        public bool ContainsSubquery { get; private set; }

        public override void ExplicitVisit(ColumnReferenceExpression node)
        {
            var identifiers = node.MultiPartIdentifier?.Identifiers;

            if (identifiers == null || identifiers.Count == 0)
                return;

            if (identifiers.Count == 1)
            {
                if (node.ColumnType == ColumnType.Regular)
                    HasUnqualifiedColumnReferences = true;

                return;
            }

            _columns.Add(string.Join(
                ".",
                identifiers.Select(x => x.Value)));
        }

        public override void ExplicitVisit(VariableReference node)
        {
            if (!string.IsNullOrWhiteSpace(node.Name))
            {
                _parameters.Add(node.Name);
                _parameterReferences.Add(node);
            }

            base.ExplicitVisit(node);
        }

        public override void ExplicitVisit(ScalarSubquery node)
        {
            ContainsSubquery = true;
        }

        public override void ExplicitVisit(QueryDerivedTable node)
        {
            ContainsSubquery = true;
        }

        public override void ExplicitVisit(OpenJsonTableReference node)
        {
            ContainsSubquery = true;
            base.ExplicitVisit(node);
        }

        public override void ExplicitVisit(QuerySpecification node)
        {
            ContainsSubquery = true;
        }
    }
}
