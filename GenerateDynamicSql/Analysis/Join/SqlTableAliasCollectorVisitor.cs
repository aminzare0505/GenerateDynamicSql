using Microsoft.SqlServer.TransactSql.ScriptDom;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Analysis.Join
{

    /// <summary>
    /// Collects table aliases from named table references.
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
            var alias = node.Alias?.Value;

            if (!string.IsNullOrWhiteSpace(alias))
            {
                _aliases.Add(alias);
            }
            else
            {
                var tableName = node.SchemaObject?.BaseIdentifier?.Value;

                if (!string.IsNullOrWhiteSpace(tableName))
                    _aliases.Add(tableName);
            }

            base.ExplicitVisit(node);
        }
        /// <summary>
        /// Visits a derived table without traversing its inner query.
        /// </summary>
        /// <param name="node">The derived table node.</param>
        public override void ExplicitVisit(QueryDerivedTable node)
        {
            var alias = node.Alias?.Value;

            if (!string.IsNullOrWhiteSpace(alias))
            {
                _aliases.Add(alias);
            }

            // Do not traverse the inner query.
        }
    }
    public sealed class QuerySpecificationCollectorVisitor : TSqlFragmentVisitor
    {
        public List<QuerySpecification> Queries { get; } = new();

        public override void ExplicitVisit(QuerySpecification node)
        {
            Queries.Add(node);
            base.ExplicitVisit(node);
        }
    }

}
