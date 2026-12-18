using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Analysis.Join
{
    using GenerateDynamicSql.Models.Join;
    using Microsoft.SqlServer.TransactSql.ScriptDom;

    /// <summary>
    /// Analyzes references from a derived table to its outer query.
    /// </summary>
    public sealed class SqlDerivedTableDependencyAnalyzer
    {
        /// <summary>
        /// Analyzes a derived table for references to outer query aliases.
        /// </summary>
        /// <param name="derivedTable">The derived table to analyze.</param>
        /// <param name="outerAliases">Aliases available in the outer query.</param>
        /// <returns>Dependency information for the derived table.</returns>
        /// <exception cref="ArgumentException">
        /// Thrown when the derived table has no alias.
        /// </exception>
        public SqlDerivedTableDependencyInfo Analyze(
            QueryDerivedTable derivedTable,
            IReadOnlyCollection<string> outerAliases)
        {
            ArgumentNullException.ThrowIfNull(derivedTable);
            ArgumentNullException.ThrowIfNull(outerAliases);

            var alias = derivedTable.Alias?.Value;

            if (string.IsNullOrWhiteSpace(alias))
            {
                throw new ArgumentException(
                    "The derived table must have an alias.",
                    nameof(derivedTable));
            }

            var visitor = new OuterAliasReferenceVisitor(outerAliases);

            if (derivedTable.QueryExpression is not null)
            {
                derivedTable.QueryExpression.Accept(visitor);
            }

            var references = visitor.ReferencedAliases
                .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return new SqlDerivedTableDependencyInfo
            {
                Alias = alias,
                IsCorrelated = references.Count > 0,
                ReferencedOuterAliases = references
            };
        }

        /// <summary>
        /// Finds references to aliases belonging to the outer query.
        /// </summary>
        private sealed class OuterAliasReferenceVisitor : TSqlFragmentVisitor
        {
            private readonly HashSet<string> _outerAliases;

            private readonly Stack<HashSet<string>> _localAliasScopes = new();

            /// <summary>
            /// Gets the referenced outer aliases.
            /// </summary>
            public HashSet<string> ReferencedAliases { get; } =
                new(StringComparer.OrdinalIgnoreCase);

            /// <summary>
            /// Initializes the visitor.
            /// </summary>
            /// <param name="outerAliases">Aliases available in the outer query.</param>
            public OuterAliasReferenceVisitor(
                IReadOnlyCollection<string> outerAliases)
            {
                _outerAliases = new HashSet<string>(
                    outerAliases,
                    StringComparer.OrdinalIgnoreCase);
            }

            /// <summary>
            /// Visits a query specification and tracks its local aliases.
            /// </summary>
            /// <param name="node">The query specification.</param>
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

            /// <summary>
            /// Visits a column reference and identifies outer alias references.
            /// </summary>
            /// <param name="node">The column reference expression.</param>
            public override void ExplicitVisit(ColumnReferenceExpression node)
            {
                var identifiers = node.MultiPartIdentifier?.Identifiers;

                if (identifiers is { Count: >= 2 })
                {
                    var qualifier = identifiers[identifiers.Count - 2].Value;

                    var isDefinedInLocalScope = _localAliasScopes
                        .Any(scope => scope.Contains(qualifier));

                    if (!isDefinedInLocalScope &&
                        _outerAliases.Contains(qualifier))
                    {
                        ReferencedAliases.Add(qualifier);
                    }
                }

                base.ExplicitVisit(node);
            }
        }

        /// <summary>
        /// Collects derived tables from a SQL fragment.
        /// </summary>
        public sealed class DerivedTableCollectorVisitor : TSqlFragmentVisitor
        {
            /// <summary>
            /// Gets the collected derived tables.
            /// </summary>
            public List<QueryDerivedTable> DerivedTables { get; } = new();

            /// <summary>
            /// Visits a derived table.
            /// </summary>
            /// <param name="node">The derived table node.</param>
            public override void ExplicitVisit(QueryDerivedTable node)
            {
                DerivedTables.Add(node);
                base.ExplicitVisit(node);
            }
        }

    }

}
