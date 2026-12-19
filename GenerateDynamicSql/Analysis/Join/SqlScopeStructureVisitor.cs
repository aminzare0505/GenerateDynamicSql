using System;
using System.Collections.Generic;
using System.Linq;
using GenerateDynamicSql.Models.Join;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace GenerateDynamicSql.Analysis.Join
{
    /// <summary>
    /// Collects table sources declared in one query or data-modification scope
    /// without descending into nested query scopes.
    /// </summary>
    internal sealed class ScopeTableCollectorVisitor : TSqlFragmentVisitor
    {
        public List<SqlScopeTableInfo> Tables { get; } = new();

        public int UnsupportedReferenceCount { get; private set; }

        /// <summary>
        /// Gets whether a table source kind other than a named base table or
        /// query derived table was encountered. Such sources are analyzed
        /// conservatively.
        /// </summary>
        public bool HasPartialReference { get; private set; }

        public override void ExplicitVisit(NamedTableReference node)
        {
            var tableName = node.SchemaObject?.BaseIdentifier?.Value;
            var alias = node.Alias?.Value;

            if (!string.IsNullOrWhiteSpace(tableName))
            {
                Tables.Add(new SqlScopeTableInfo
                {
                    TableName = tableName,
                    TableIdentifiers = node.SchemaObject?.Identifiers
                        ?.Select(x => x.Value)
                        .ToArray()
                        ?? Array.Empty<string>(),
                    Alias = alias,
                    IsDerivedTable = false,
                    SourceKind = SqlTableSourceKind.NamedTable
                });
            }
            else
            {
                UnsupportedReferenceCount++;
            }
        }

        public override void ExplicitVisit(QueryDerivedTable node)
        {
            var alias = node.Alias?.Value;

            if (!string.IsNullOrWhiteSpace(alias))
            {
                Tables.Add(new SqlScopeTableInfo
                {
                    TableName = alias,
                    TableIdentifiers = new[] { alias },
                    Alias = alias,
                    IsDerivedTable = true,
                    SourceKind = SqlTableSourceKind.DerivedTable
                });
            }
            else
            {
                UnsupportedReferenceCount++;
            }

            // The derived query is a separate nested scope.
        }

        public override void ExplicitVisit(VariableTableReference node)
        {
            RecordTable(node, SqlTableSourceKind.TableVariable,
                node.Variable?.Name ?? node.Alias?.Value);
        }

        public override void ExplicitVisit(SchemaObjectFunctionTableReference node)
        {
            RecordTable(node, SqlTableSourceKind.TableValuedFunction,
                node.SchemaObject?.BaseIdentifier?.Value ?? node.Alias?.Value);
        }

        public override void ExplicitVisit(BuiltInFunctionTableReference node)
        {
            RecordTable(node, SqlTableSourceKind.TableValuedFunction,
                node.Name?.Value ?? node.Alias?.Value);
        }

        public override void ExplicitVisit(GlobalFunctionTableReference node)
        {
            RecordTable(node, SqlTableSourceKind.TableValuedFunction,
                node.Name?.Value ?? node.Alias?.Value);
        }

        public override void ExplicitVisit(VariableMethodCallTableReference node)
        {
            RecordTable(node, SqlTableSourceKind.TableValuedFunction,
                node.MethodName?.Value ?? node.Alias?.Value);
        }

        public override void ExplicitVisit(OpenJsonTableReference node)
        {
            RecordTable(node, SqlTableSourceKind.OpenJson,
                node.Alias?.Value ?? "OPENJSON");
        }

        public override void ExplicitVisit(PivotedTableReference node)
        {
            RecordTable(node, SqlTableSourceKind.Pivot,
                node.Alias?.Value ?? "PIVOT");

            // PIVOT operates on a source table reference in the same scope.
            node.TableReference?.Accept(this);
        }

        public override void ExplicitVisit(UnpivotedTableReference node)
        {
            RecordTable(node, SqlTableSourceKind.Unpivot,
                node.Alias?.Value ?? "UNPIVOT");

            // UNPIVOT operates on a source table reference in the same scope.
            node.TableReference?.Accept(this);
        }

        public override void ExplicitVisit(OpenXmlTableReference node)
        {
            RecordTable(node, SqlTableSourceKind.Other,
                node.TableName?.BaseIdentifier?.Value
                ?? node.Alias?.Value
                ?? "OPENXML");
        }

        public override void ExplicitVisit(OpenRowsetTableReference node)
        {
            RecordTable(node, SqlTableSourceKind.Other,
                node.Alias?.Value ?? "OPENROWSET");
        }

        public override void ExplicitVisit(OpenQueryTableReference node)
        {
            RecordTable(node, SqlTableSourceKind.Other,
                node.Alias?.Value
                ?? node.LinkedServer?.Value
                ?? "OPENQUERY");
        }

        public override void ExplicitVisit(FullTextTableReference node)
        {
            RecordTable(node, SqlTableSourceKind.TableValuedFunction,
                node.TableName?.BaseIdentifier?.Value
                ?? node.Alias?.Value
                ?? "FULLTEXTTABLE");
        }

        public override void ExplicitVisit(SemanticTableReference node)
        {
            RecordTable(node, SqlTableSourceKind.TableValuedFunction,
                node.TableName?.BaseIdentifier?.Value
                ?? node.Alias?.Value
                ?? "SEMANTICKEYPHRASETABLE");
        }

        public override void ExplicitVisit(InlineDerivedTable node)
        {
            RecordTable(node, SqlTableSourceKind.DerivedTable,
                node.Alias?.Value ?? "VALUES");
        }

        public override void ExplicitVisit(AdHocTableReference node)
        {
            RecordTable(node, SqlTableSourceKind.Other,
                node.Alias?.Value ?? "OPENROWSET");
        }

        public override void ExplicitVisit(BulkOpenRowset node)
        {
            RecordTable(node, SqlTableSourceKind.Other,
                node.Alias?.Value ?? "OPENROWSET");
        }

        public override void ExplicitVisit(InternalOpenRowset node)
        {
            RecordTable(node, SqlTableSourceKind.Other,
                node.Alias?.Value ?? "OPENROWSET");
        }

        public override void ExplicitVisit(OpenRowsetCosmos node)
        {
            RecordTable(node, SqlTableSourceKind.Other,
                node.Alias?.Value ?? "OPENROWSET");
        }

        public override void ExplicitVisit(ChangeTableChangesTableReference node)
        {
            RecordTable(node, SqlTableSourceKind.Other,
                node.Alias?.Value
                ?? node.Target?.BaseIdentifier?.Value
                ?? "CHANGETABLE");
        }

        public override void ExplicitVisit(ChangeTableVersionTableReference node)
        {
            RecordTable(node, SqlTableSourceKind.Other,
                node.Alias?.Value
                ?? node.Target?.BaseIdentifier?.Value
                ?? "CHANGETABLE");
        }

        public override void ExplicitVisit(DataModificationTableReference node)
        {
            RecordTable(node, SqlTableSourceKind.Other,
                node.Alias?.Value ?? "OUTPUT");
        }

        public override void ExplicitVisit(PredictTableReference node)
        {
            RecordTable(node, SqlTableSourceKind.Other,
                node.Alias?.Value ?? "PREDICT");
        }

        public override void ExplicitVisit(VectorSearchTableReference node)
        {
            RecordTable(node, SqlTableSourceKind.Other,
                node.Alias?.Value ?? "VECTOR_SEARCH");
        }

        public override void ExplicitVisit(AIGenerateChunksTableReference node)
        {
            RecordTable(node, SqlTableSourceKind.Other,
                node.Alias?.Value ?? "AI_GENERATE_CHUNKS");
        }

        public override void ExplicitVisit(AIGenerateFixedChunksTableReference node)
        {
            RecordTable(node, SqlTableSourceKind.Other,
                node.Alias?.Value ?? "AI_GENERATE_CHUNKS");
        }

        public override void ExplicitVisit(JoinParenthesisTableReference node)
        {
            // Same scope; continue into the parenthesized join tree.
            base.ExplicitVisit(node);
        }

        public override void ExplicitVisit(OdbcQualifiedJoinTableReference node)
        {
            // Same scope; continue into the ODBC join table reference.
            base.ExplicitVisit(node);
        }

        public override void ExplicitVisit(ScalarSubquery node)
        {
            // Nested query scope.
        }

        public override void ExplicitVisit(QuerySpecification node)
        {
            // Nested query scope.
        }

        private void RecordTable(
            TableReferenceWithAlias node,
            SqlTableSourceKind sourceKind,
            string? tableName)
        {
            var alias = node.Alias?.Value;

            if (string.IsNullOrWhiteSpace(tableName))
            {
                UnsupportedReferenceCount++;
                return;
            }

            if (sourceKind is not (
                    SqlTableSourceKind.NamedTable or
                    SqlTableSourceKind.DerivedTable))
            {
                HasPartialReference = true;
            }

            // Avoid recording the same source twice when it was already
            // reached through another visitor path.
            foreach (var existing in Tables)
            {
                if (existing.SourceKind == sourceKind &&
                    string.Equals(existing.TableName, tableName, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(existing.Alias, alias, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
            }

            Tables.Add(new SqlScopeTableInfo
            {
                TableName = tableName,
                TableIdentifiers = GetTableIdentifiers(node),
                Alias = alias,
                IsDerivedTable =
                    sourceKind is SqlTableSourceKind.DerivedTable,
                SourceKind = sourceKind
            });
        }

        internal static SqlTableSourceKind GetSourceKind(TableReference node)
        {
            return node switch
            {
                NamedTableReference => SqlTableSourceKind.NamedTable,
                QueryDerivedTable => SqlTableSourceKind.DerivedTable,
                SchemaObjectFunctionTableReference => SqlTableSourceKind.TableValuedFunction,
                VariableMethodCallTableReference => SqlTableSourceKind.TableValuedFunction,
                BuiltInFunctionTableReference => SqlTableSourceKind.TableValuedFunction,
                GlobalFunctionTableReference => SqlTableSourceKind.TableValuedFunction,
                FullTextTableReference => SqlTableSourceKind.TableValuedFunction,
                SemanticTableReference => SqlTableSourceKind.TableValuedFunction,
                VariableTableReference => SqlTableSourceKind.TableVariable,
                OpenJsonTableReference => SqlTableSourceKind.OpenJson,
                PivotedTableReference => SqlTableSourceKind.Pivot,
                UnpivotedTableReference => SqlTableSourceKind.Unpivot,
                InlineDerivedTable => SqlTableSourceKind.DerivedTable,
                _ => SqlTableSourceKind.Other
            };
        }

        internal static string? GetTableName(
            TableReference node,
            SqlTableSourceKind sourceKind,
            string? alias)
        {
            return node switch
            {
                NamedTableReference named =>
                    named.SchemaObject?.BaseIdentifier?.Value ?? alias,
                QueryDerivedTable => alias,
                SchemaObjectFunctionTableReference function =>
                    function.SchemaObject?.BaseIdentifier?.Value ?? alias,
                VariableMethodCallTableReference method =>
                    method.MethodName?.Value ?? alias,
                BuiltInFunctionTableReference builtIn =>
                    builtIn.Name?.Value ?? alias,
                GlobalFunctionTableReference global =>
                    global.Name?.Value ?? alias,
                VariableTableReference variable =>
                    variable.Variable?.Name ?? alias,
                OpenJsonTableReference => alias ?? "OPENJSON",
                PivotedTableReference => alias ?? "PIVOT",
                UnpivotedTableReference => alias ?? "UNPIVOT",
                InlineDerivedTable => alias ?? "VALUES",
                OpenXmlTableReference openXml =>
                    openXml.TableName?.BaseIdentifier?.Value ?? alias ?? "OPENXML",
                OpenRowsetTableReference openRowset =>
                    openRowset.Alias?.Value ?? alias ?? "OPENROWSET",
                OpenQueryTableReference openQuery =>
                    openQuery.Alias?.Value ?? alias ?? "OPENQUERY",
                FullTextTableReference fullText =>
                    fullText.TableName?.BaseIdentifier?.Value ?? alias ?? "FULLTEXTTABLE",
                SemanticTableReference semantic =>
                    semantic.TableName?.BaseIdentifier?.Value ?? alias ?? "SEMANTICKEYPHRASETABLE",
                AdHocTableReference => alias ?? "OPENROWSET",
                _ => alias ?? node.GetType().Name.Replace("Reference", string.Empty)
            };
        }

        internal static IReadOnlyList<string> GetTableIdentifiers(TableReference node)
        {
            return node switch
            {
                NamedTableReference named =>
                    named.SchemaObject?.Identifiers
                        ?.Select(x => x.Value)
                        .ToArray()
                    ?? Array.Empty<string>(),
                SchemaObjectFunctionTableReference function =>
                    function.SchemaObject?.Identifiers
                        ?.Select(x => x.Value)
                        .ToArray()
                    ?? Array.Empty<string>(),
                VariableTableReference variable when
                    !string.IsNullOrWhiteSpace(variable.Variable?.Name) =>
                    new[] { variable.Variable!.Name },
                QueryDerivedTable derived when
                    !string.IsNullOrWhiteSpace(derived.Alias?.Value) =>
                    new[] { derived.Alias!.Value },
                InlineDerivedTable inline when
                    !string.IsNullOrWhiteSpace(inline.Alias?.Value) =>
                    new[] { inline.Alias!.Value },
                BuiltInFunctionTableReference builtIn when
                    !string.IsNullOrWhiteSpace(builtIn.Name?.Value) =>
                    new[] { builtIn.Name!.Value },
                GlobalFunctionTableReference global when
                    !string.IsNullOrWhiteSpace(global.Name?.Value) =>
                    new[] { global.Name!.Value },
                VariableMethodCallTableReference method when
                    !string.IsNullOrWhiteSpace(method.MethodName?.Value) =>
                    new[] { method.MethodName!.Value },
                _ => Array.Empty<string>()
            };
        }
    }

    /// <summary>
    /// Finds references from one scope to exposed names declared by enclosing
    /// scopes. Nested query scopes are handled as child scopes.
    /// </summary>
    internal sealed class ScopeOuterReferenceVisitor : TSqlFragmentVisitor
    {
        private readonly TSqlFragment _root;
        private readonly HashSet<string> _localAliases;
        private readonly HashSet<string> _outerAliases;

        public HashSet<string> ReferencedAliases { get; } =
            new(StringComparer.OrdinalIgnoreCase);

        public ScopeOuterReferenceVisitor(
            TSqlFragment root,
            IReadOnlyCollection<string> localAliases,
            IReadOnlyCollection<string> outerAliases)
        {
            _root = root;
            _localAliases = new HashSet<string>(
                localAliases,
                StringComparer.OrdinalIgnoreCase);
            _outerAliases = new HashSet<string>(
                outerAliases,
                StringComparer.OrdinalIgnoreCase);
        }

        public override void ExplicitVisit(QuerySpecification node)
        {
            if (!ReferenceEquals(node, _root))
                return;

            base.ExplicitVisit(node);
        }

        public override void ExplicitVisit(QueryDerivedTable node)
        {
        }

        public override void ExplicitVisit(ScalarSubquery node)
        {
        }

        public override void ExplicitVisit(ColumnReferenceExpression node)
        {
            var identifiers = node.MultiPartIdentifier?.Identifiers;

            if (identifiers is { Count: >= 2 })
            {
                var qualifier = string.Join(
                    ".",
                    identifiers.Take(identifiers.Count - 1).Select(x => x.Value));

                if (!_localAliases.Contains(qualifier) &&
                    _outerAliases.Contains(qualifier))
                {
                    ReferencedAliases.Add(qualifier);
                }
            }

            base.ExplicitVisit(node);
        }
    }

    /// <summary>
    /// Records parameter or variable usages for a non-predicate clause while
    /// stopping at nested query scopes.
    /// </summary>
    internal sealed class ParameterUsageCollectorVisitor : TSqlFragmentVisitor
    {
        private readonly SqlAnalysisModelCollector _collector;
        private readonly int _scopeId;
        private readonly SqlAnalysisClause _clause;
        private readonly int? _predicateId;
        private readonly int? _fragmentId;

        public ParameterUsageCollectorVisitor(
            SqlAnalysisModelCollector collector,
            int scopeId,
            SqlAnalysisClause clause,
            int? predicateId = null,
            int? fragmentId = null)
        {
            _collector = collector;
            _scopeId = scopeId;
            _clause = clause;
            _predicateId = predicateId;
            _fragmentId = fragmentId;
        }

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
            {
                _collector.AddParameterUsage(
                    node.Name,
                    new SqlParameterUsageInfo
                    {
                        ScopeId = _scopeId,
                        Clause = _clause,
                        PredicateId = _predicateId,
                        FragmentId = _fragmentId,
                        StartOffset = node.StartOffset,
                        FragmentLength = node.FragmentLength
                    });
            }

            base.ExplicitVisit(node);
        }
    }
}
