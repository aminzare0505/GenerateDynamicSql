using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GenerateDynamicSql.Models.Join;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace GenerateDynamicSql.Analysis.Join
{
    /// <summary>
    /// Collects scopes, predicates, fragments, and parameter information while
    /// the JOIN analysis visitor traverses the AST.
    /// </summary>
    internal sealed class SqlAnalysisModelCollector
    {
        private readonly List<ScopeBuilder> _scopes = new();
        private readonly Dictionary<int, ScopeBuilder> _scopesById = new();
        private readonly List<SqlPredicateInfo> _predicates = new();
        private readonly List<SqlQueryFragmentInfo> _fragments = new();
        private readonly Dictionary<string, ParameterBuilder> _parameters =
            new(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _parameterOrder = new();
        private readonly Sql160ScriptGenerator _generator = new();

        private int _nextScopeId = 1;
        private int _nextPredicateId = 1;
        private int _nextFragmentId = 1;

        public IReadOnlyList<SqlPredicateInfo> Predicates => _predicates;

        public IReadOnlyList<SqlQueryFragmentInfo> Fragments => _fragments;

        public int RegisterScope(
            int? parentScopeId,
            SqlQueryScopeKind queryKind,
            SqlStatementKind statementKind,
            IReadOnlyList<SqlScopeTableInfo> tables,
            IReadOnlyCollection<string> aliases,
            bool queryUsesDistinct,
            bool queryUsesAggregates,
            bool queryUsesTop,
            int startOffset,
            int fragmentLength)
        {
            var scope = new ScopeBuilder
            {
                ScopeId = _nextScopeId++,
                ParentScopeId = parentScopeId,
                QueryKind = queryKind,
                StatementKind = statementKind,
                Tables = tables,
                Aliases = aliases.ToList(),
                QueryUsesDistinct = queryUsesDistinct,
                QueryUsesAggregates = queryUsesAggregates,
                QueryUsesTop = queryUsesTop,
                StartOffset = startOffset,
                FragmentLength = fragmentLength
            };

            _scopes.Add(scope);
            _scopesById[scope.ScopeId] = scope;

            if (parentScopeId.HasValue &&
                _scopesById.TryGetValue(parentScopeId.Value, out var parent))
            {
                parent.ChildScopeIds.Add(scope.ScopeId);
            }

            return scope.ScopeId;
        }

        public void SetOuterReferencedAliases(
            int scopeId,
            IEnumerable<string> aliases)
        {
            if (!_scopesById.TryGetValue(scopeId, out var scope))
                return;

            scope.OuterReferencedAliases = aliases
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public void RecordScopeAmbiguity(int scopeId)
        {
            if (_scopesById.TryGetValue(scopeId, out var scope))
                scope.HasAmbiguity = true;
        }

        public void RecordScopeUnsupported(int scopeId)
        {
            if (_scopesById.TryGetValue(scopeId, out var scope))
                scope.HasUnsupported = true;
        }

        public void RecordScopePartial(int scopeId)
        {
            if (_scopesById.TryGetValue(scopeId, out var scope))
                scope.HasPartialAnalysis = true;
        }

        public void RecordScopeRequiresManualReview(int scopeId)
        {
            if (_scopesById.TryGetValue(scopeId, out var scope))
                scope.HasManualReview = true;
        }

        public string GenerateText(TSqlFragment fragment)
        {
            ArgumentNullException.ThrowIfNull(fragment);

            _generator.GenerateScript(fragment, out var text);
            return text.Trim();
        }

        public void AddParameterDeclaration(
            DeclareVariableElement element,
            bool isProcedureParameter)
        {
            ArgumentNullException.ThrowIfNull(element);

            var name = element.VariableName?.Value;

            if (string.IsNullOrWhiteSpace(name))
                return;

            var builder = GetOrCreateParameter(name);

            if (builder.IsDeclared)
                return;

            builder.IsDeclared = true;
            builder.Kind = isProcedureParameter
                ? SqlParameterKind.ProcedureParameter
                : SqlParameterKind.LocalVariable;
            builder.DataType = element.DataType is null
                ? null
                : GenerateText(element.DataType);
            builder.DefaultValue = element.Value is null
                ? null
                : GenerateText(element.Value);
            builder.IsNullable = element.Nullable is null
                ? null
                : element.Nullable.Nullable;
            builder.IsOutput =
                element is ProcedureParameter procedureParameter &&
                procedureParameter.Modifier == ParameterModifier.Output;

            ApplyTypeParameters(builder, element.DataType);
        }

        public void AddTableVariableDeclaration(
            DeclareTableVariableStatement statement)
        {
            ArgumentNullException.ThrowIfNull(statement);

            var name = statement.Body?.VariableName?.Value;

            if (string.IsNullOrWhiteSpace(name))
                return;

            var builder = GetOrCreateParameter(name);

            if (builder.IsDeclared)
                return;

            builder.IsDeclared = true;
            builder.Kind = SqlParameterKind.TableVariable;
            builder.DataType = "TABLE";
        }

        public void AddParameterUsage(
            string name,
            SqlParameterUsageInfo usage)
        {
            if (string.IsNullOrWhiteSpace(name) || usage is null)
                return;

            var builder = GetOrCreateParameter(name);
            builder.Usages.Add(usage);
        }

        public int AddPredicate(
            int scopeId,
            int? parentPredicateId,
            SqlPredicateType predicateType,
            SqlLogicalOperator logicalOperator,
            bool isNegated,
            BooleanExpression expression,
            SqlAnalysisClause clause,
            IReadOnlyList<string> referencedColumns,
            IReadOnlyList<string> referencedParameters,
            IReadOnlyList<VariableReference>? parameterReferences,
            bool hasUnqualifiedColumns,
            IReadOnlyCollection<string> optionalParameters,
            SqlAnalysisStatus status,
            SqlAnalysisConfidence confidence)
        {
            var predicateId = _nextPredicateId++;
            var fragmentId = _nextFragmentId++;

            var canBecomeOptional =
                optionalParameters is { Count: > 0 };

            var fragment = new SqlQueryFragmentInfo
            {
                FragmentId = fragmentId,
                ScopeId = scopeId,
                Clause = clause,
                Text = GenerateText(expression),
                StartOffset = expression.StartOffset,
                FragmentLength = expression.FragmentLength,
                ReferencedColumns = referencedColumns,
                ReferencedParameters = referencedParameters,
                HasUnqualifiedColumnReferences = hasUnqualifiedColumns,
                CanBecomeOptional = canBecomeOptional,
                AnalysisStatus = status,
                AnalysisConfidence = confidence
            };

            _fragments.Add(fragment);

            _predicates.Add(new SqlPredicateInfo
            {
                PredicateId = predicateId,
                ParentPredicateId = parentPredicateId,
                ScopeId = scopeId,
                PredicateType = predicateType,
                LogicalOperator = logicalOperator,
                IsNegated = isNegated,
                Fragment = fragment
            });

            UpdateScopeFromPredicate(scopeId, fragment);

            foreach (var parameterName in referencedParameters)
            {
                var parameter = GetOrCreateParameter(parameterName);
                parameter.PredicateIds.Add(predicateId);
                parameter.FragmentIds.Add(fragmentId);

                if (optionalParameters.Contains(
                        parameterName,
                        StringComparer.OrdinalIgnoreCase))
                {
                    parameter.CanMakePredicateOptional = true;
                }
            }

            if (parameterReferences is not null)
            {
                foreach (var reference in parameterReferences)
                {
                    var referenceName = reference.Name;

                    if (string.IsNullOrWhiteSpace(referenceName))
                        continue;

                    AddParameterUsage(
                        referenceName,
                        new SqlParameterUsageInfo
                        {
                            ScopeId = scopeId,
                            Clause = clause,
                            PredicateId = predicateId,
                            FragmentId = fragmentId,
                            StartOffset = reference.StartOffset,
                            FragmentLength = reference.FragmentLength
                        });
                }
            }

            return predicateId;
        }

        public IReadOnlyList<SqlQueryScopeInfo> BuildScopes()
        {
            return _scopes
                .Select(scope =>
                {
                    var (status, confidence) = ResolveScopeStatus(scope);

                    return new SqlQueryScopeInfo
                    {
                        ScopeId = scope.ScopeId,
                        ParentScopeId = scope.ParentScopeId,
                        QueryKind = scope.QueryKind,
                        StatementKind = scope.StatementKind,
                        StartOffset = scope.StartOffset,
                        FragmentLength = scope.FragmentLength,
                        Tables = scope.Tables,
                        Aliases = scope.Aliases,
                        OuterReferencedAliases = scope.OuterReferencedAliases,
                        ChildScopeIds = scope.ChildScopeIds.ToList(),
                        AnalysisStatus = status,
                        AnalysisConfidence = confidence,
                        QueryUsesDistinct = scope.QueryUsesDistinct,
                        QueryUsesAggregates = scope.QueryUsesAggregates,
                        QueryUsesTop = scope.QueryUsesTop
                    };
                })
                .ToList();
        }

        public IReadOnlyList<SqlParameterAnalysisInfo> BuildParameters()
        {
            return _parameterOrder
                .Select(name => _parameters[name])
                .Select(parameter => new SqlParameterAnalysisInfo
                {
                    Name = parameter.Name,
                    Kind = parameter.IsDeclared
                        ? parameter.Kind
                        : SqlParameterKind.ReferenceOnly,
                    IsDeclared = parameter.IsDeclared,
                    DataType = parameter.DataType,
                    Length = parameter.Length,
                    IsMaxLength = parameter.IsMaxLength,
                    Precision = parameter.Precision,
                    Scale = parameter.Scale,
                    DefaultValue = parameter.DefaultValue,
                    IsOutput = parameter.IsOutput,
                    IsNullable = parameter.IsNullable,
                    Usages = parameter.Usages.ToList(),
                    DependentPredicateIds = parameter.PredicateIds.ToList(),
                    DependentFragmentIds = parameter.FragmentIds.ToList(),
                    CanMakePredicateOptional = parameter.CanMakePredicateOptional
                })
                .ToList();
        }

        private static (SqlAnalysisStatus Status, SqlAnalysisConfidence Confidence)
            ResolveScopeStatus(ScopeBuilder scope)
        {
            if (scope.HasUnsupported)
            {
                return (scope.Tables.Count == 0
                        ? SqlAnalysisStatus.Unsupported
                        : SqlAnalysisStatus.PartiallyAnalyzed,
                    SqlAnalysisConfidence.Low);
            }

            if (scope.HasAmbiguity)
                return (SqlAnalysisStatus.Ambiguous, SqlAnalysisConfidence.Low);

            if (scope.HasManualReview ||
                scope.StatementKind == SqlStatementKind.Merge)
            {
                return (
                    SqlAnalysisStatus.RequiresManualReview,
                    SqlAnalysisConfidence.Low);
            }

            if (scope.HasPartialAnalysis)
            {
                return (
                    SqlAnalysisStatus.PartiallyAnalyzed,
                    SqlAnalysisConfidence.Medium);
            }

            return (SqlAnalysisStatus.FullyAnalyzed, SqlAnalysisConfidence.High);
        }

        private void UpdateScopeFromPredicate(
            int scopeId,
            SqlQueryFragmentInfo fragment)
        {
            if (!_scopesById.TryGetValue(scopeId, out var scope))
                return;

            if (fragment.HasUnqualifiedColumnReferences)
                scope.HasAmbiguity = true;

            switch (fragment.AnalysisStatus)
            {
                case SqlAnalysisStatus.Unsupported:
                    scope.HasUnsupported = true;
                    break;

                case SqlAnalysisStatus.PartiallyAnalyzed:
                    scope.HasPartialAnalysis = true;
                    break;

                case SqlAnalysisStatus.RequiresManualReview:
                    scope.HasManualReview = true;
                    break;

                case SqlAnalysisStatus.Ambiguous:
                    scope.HasAmbiguity = true;
                    break;
            }
        }

        private ParameterBuilder GetOrCreateParameter(string name)
        {
            if (_parameters.TryGetValue(name, out var existing))
                return existing;

            var builder = new ParameterBuilder(name);
            _parameters[name] = builder;
            _parameterOrder.Add(name);
            return builder;
        }

        private static void ApplyTypeParameters(
            ParameterBuilder builder,
            DataTypeReference? dataType)
        {
            if (dataType is not ParameterizedDataTypeReference parameterized ||
                parameterized.Parameters is null ||
                parameterized.Parameters.Count == 0)
            {
                return;
            }

            var values = parameterized.Parameters
                .Select(GetLiteralText)
                .ToList();

            if (values.Count == 0)
                return;

            var typeName = dataType.Name?.BaseIdentifier?.Value?.ToLowerInvariant()
                ?? string.Empty;

            var firstIsMax = IsMaxLiteral(parameterized.Parameters[0], values[0]);
            var firstValue = ParseInteger(values[0]);

            switch (typeName)
            {
                case "decimal":
                case "dec":
                case "numeric":
                    if (firstValue.HasValue)
                        builder.Precision = firstValue.Value;

                    if (values.Count > 1)
                    {
                        var scale = ParseInteger(values[1]);
                        if (scale.HasValue)
                            builder.Scale = scale.Value;
                    }

                    break;

                case "float":
                case "datetime2":
                case "datetimeoffset":
                case "time":
                    if (firstValue.HasValue)
                        builder.Precision = firstValue.Value;
                    break;

                default:
                    if (firstIsMax)
                    {
                        builder.Length = -1;
                        builder.IsMaxLength = true;
                    }
                    else if (firstValue.HasValue)
                    {
                        builder.Length = firstValue.Value;
                    }

                    break;
            }
        }

        private static string GetLiteralText(Literal literal)
        {
            return literal.Value ?? string.Empty;
        }

        private static bool IsMaxLiteral(Literal literal, string value)
        {
            return literal is MaxLiteral ||
                   string.Equals(value, "MAX", StringComparison.OrdinalIgnoreCase);
        }

        private static int? ParseInteger(string value)
        {
            return int.TryParse(
                value,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var parsed)
                ? parsed
                : null;
        }

        private sealed class ScopeBuilder
        {
            public int ScopeId { get; init; }

            public int? ParentScopeId { get; init; }

            public SqlQueryScopeKind QueryKind { get; init; }

            public SqlStatementKind StatementKind { get; init; }

            public int StartOffset { get; init; }

            public int FragmentLength { get; init; }

            public IReadOnlyList<SqlScopeTableInfo> Tables { get; init; }
                = Array.Empty<SqlScopeTableInfo>();

            public IReadOnlyList<string> Aliases { get; init; }
                = Array.Empty<string>();

            public bool QueryUsesDistinct { get; init; }

            public bool QueryUsesAggregates { get; init; }

            public bool QueryUsesTop { get; init; }

            public IReadOnlyList<string> OuterReferencedAliases { get; set; }
                = Array.Empty<string>();

            public List<int> ChildScopeIds { get; } = new();

            public bool HasAmbiguity { get; set; }

            public bool HasUnsupported { get; set; }

            public bool HasPartialAnalysis { get; set; }

            public bool HasManualReview { get; set; }
        }

        private sealed class ParameterBuilder
        {
            public ParameterBuilder(string name)
            {
                Name = name;
            }

            public string Name { get; }

            public SqlParameterKind Kind { get; set; }
                = SqlParameterKind.Unknown;

            public bool IsDeclared { get; set; }

            public string? DataType { get; set; }

            public int? Length { get; set; }

            public bool IsMaxLength { get; set; }

            public int? Precision { get; set; }

            public int? Scale { get; set; }

            public string? DefaultValue { get; set; }

            public bool IsOutput { get; set; }

            public bool? IsNullable { get; set; }

            public List<SqlParameterUsageInfo> Usages { get; } = new();

            public SortedSet<int> PredicateIds { get; } = new();

            public SortedSet<int> FragmentIds { get; } = new();

            public bool CanMakePredicateOptional { get; set; }
        }
    }
}
