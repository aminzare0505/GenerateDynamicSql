using Microsoft.SqlServer.TransactSql.ScriptDom;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Analysis.Join
{

    /// <summary>
    /// Collects exposed table names from named, derived, and other table
    /// sources. Aliased tables contribute their alias only; unaliased named
    /// tables and table-valued functions contribute their base name and
    /// fully qualified name.
    /// </summary>
    public sealed class SqlTableAliasCollectorVisitor : TSqlFragmentVisitor
    {
        private readonly HashSet<string> _aliases =
            new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Gets the collected aliases.
        /// </summary>
        public IReadOnlyCollection<string> Aliases => _aliases;

        /// <summary>
        /// Visits a named table reference.
        /// </summary>
        /// <param name="node">The named table reference.</param>
        public override void ExplicitVisit(NamedTableReference node)
        {
            AddSchemaObjectNames(node.SchemaObject, node.Alias?.Value);
        }

        /// <summary>
        /// Stops traversal when entering a derived table without traversing its inner query.
        /// </summary>
        /// <param name="node">The derived table node.</param>
        public override void ExplicitVisit(QueryDerivedTable node)
        {
            AddAlias(node.Alias?.Value);

            // Do not traverse the inner query.
        }

        /// <summary>
        /// Stops traversal when entering a scalar subquery or subquery predicate.
        /// Aliases declared inside a nested query are not exposed in this scope.
        /// </summary>
        /// <param name="node">The scalar subquery node.</param>
        public override void ExplicitVisit(ScalarSubquery node)
        {
            // Do not traverse the inner query.
        }

        public override void ExplicitVisit(VariableTableReference node)
        {
            var alias = node.Alias?.Value;
            AddAlias(alias);
            if (string.IsNullOrWhiteSpace(alias))
                AddAlias(node.Variable?.Name);
        }

        public override void ExplicitVisit(SchemaObjectFunctionTableReference node)
        {
            AddSchemaObjectNames(node.SchemaObject, node.Alias?.Value);
        }

        public override void ExplicitVisit(BuiltInFunctionTableReference node)
        {
            AddNameOrAlias(node.Name?.Value, node.Alias?.Value);
        }

        public override void ExplicitVisit(GlobalFunctionTableReference node)
        {
            AddNameOrAlias(node.Name?.Value, node.Alias?.Value);
        }

        public override void ExplicitVisit(VariableMethodCallTableReference node)
        {
            AddNameOrAlias(node.MethodName?.Value, node.Alias?.Value);
        }

        public override void ExplicitVisit(OpenJsonTableReference node)
        {
            AddAlias(node.Alias?.Value);
        }

        public override void ExplicitVisit(PivotedTableReference node)
        {
            AddAlias(node.Alias?.Value);

            // Do not expose the consumed PIVOT source alias in this scope.
        }

        public override void ExplicitVisit(UnpivotedTableReference node)
        {
            AddAlias(node.Alias?.Value);

            // Do not expose the consumed UNPIVOT source alias in this scope.
        }

        public override void ExplicitVisit(InlineDerivedTable node)
        {
            AddAlias(node.Alias?.Value);
        }

        public override void ExplicitVisit(OpenXmlTableReference node)
        {
            AddNameOrAlias(
                node.TableName?.BaseIdentifier?.Value,
                node.Alias?.Value);
        }

        public override void ExplicitVisit(OpenRowsetTableReference node)
        {
            AddAlias(node.Alias?.Value);
        }

        public override void ExplicitVisit(OpenQueryTableReference node)
        {
            AddAlias(node.Alias?.Value);
        }

        public override void ExplicitVisit(FullTextTableReference node)
        {
            AddNameOrAlias(
                node.TableName?.BaseIdentifier?.Value,
                node.Alias?.Value);
        }

        public override void ExplicitVisit(SemanticTableReference node)
        {
            AddNameOrAlias(
                node.TableName?.BaseIdentifier?.Value,
                node.Alias?.Value);
        }

        public override void ExplicitVisit(AdHocTableReference node)
        {
            AddAlias(node.Alias?.Value);
        }

        public override void ExplicitVisit(BulkOpenRowset node)
        {
            AddAlias(node.Alias?.Value);
        }

        public override void ExplicitVisit(InternalOpenRowset node)
        {
            AddAlias(node.Alias?.Value);
        }

        public override void ExplicitVisit(OpenRowsetCosmos node)
        {
            AddAlias(node.Alias?.Value);
        }

        public override void ExplicitVisit(ChangeTableChangesTableReference node)
        {
            AddNameOrAlias(
                node.Target?.BaseIdentifier?.Value,
                node.Alias?.Value);
        }

        public override void ExplicitVisit(ChangeTableVersionTableReference node)
        {
            AddNameOrAlias(
                node.Target?.BaseIdentifier?.Value,
                node.Alias?.Value);
        }

        public override void ExplicitVisit(DataModificationTableReference node)
        {
            AddAlias(node.Alias?.Value);
        }

        public override void ExplicitVisit(PredictTableReference node)
        {
            AddAlias(node.Alias?.Value);
        }

        public override void ExplicitVisit(VectorSearchTableReference node)
        {
            AddAlias(node.Alias?.Value);
        }

        public override void ExplicitVisit(AIGenerateChunksTableReference node)
        {
            AddAlias(node.Alias?.Value);
        }

        public override void ExplicitVisit(AIGenerateFixedChunksTableReference node)
        {
            AddAlias(node.Alias?.Value);
        }

        public override void ExplicitVisit(JoinParenthesisTableReference node)
        {
            // Parenthesized joins share this scope.
            base.ExplicitVisit(node);
        }

        public override void ExplicitVisit(OdbcQualifiedJoinTableReference node)
        {
            // ODBC join table references share this scope.
            base.ExplicitVisit(node);
        }

        private void AddAlias(string? alias)
        {
            if (!string.IsNullOrWhiteSpace(alias))
                _aliases.Add(alias);
        }

        private void AddNameOrAlias(string? name, string? alias)
        {
            if (!string.IsNullOrWhiteSpace(alias))
            {
                _aliases.Add(alias);
                return;
            }

            if (!string.IsNullOrWhiteSpace(name))
                _aliases.Add(name);
        }

        private void AddSchemaObjectNames(
            SchemaObjectName? schemaObject,
            string? alias)
        {
            if (!string.IsNullOrWhiteSpace(alias))
            {
                _aliases.Add(alias);
                return;
            }

            var identifiers = schemaObject?.Identifiers;

            if (identifiers == null || identifiers.Count == 0)
                return;

            // Add base table name.
            _aliases.Add(identifiers[^1].Value);

            // Add fully qualified table name.
            if (identifiers.Count > 1)
            {
                _aliases.Add(
                    string.Join(
                        ".",
                        identifiers.Select(x => x.Value)));
            }
        }
    }

    /// <summary>
    /// Collects all query specifications from a SQL fragment.
    /// </summary>
    public sealed class QuerySpecificationCollectorVisitor : TSqlFragmentVisitor
    {
        /// <summary>
        /// Gets the collected query specifications.
        /// </summary>
        public List<QuerySpecification> Queries { get; } = new();

        /// <summary>
        /// Visits a query specification and continues into nested queries.
        /// </summary>
        /// <param name="node">The query specification node.</param>
        public override void ExplicitVisit(QuerySpecification node)
        {
            Queries.Add(node);
            base.ExplicitVisit(node);
        }
    }

}
