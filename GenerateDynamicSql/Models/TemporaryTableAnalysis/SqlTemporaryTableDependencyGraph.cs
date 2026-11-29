using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models.TemporaryTableAnalysis
{
    /// <summary>
    /// Represents the dependency graph of SQL temporary tables.
    /// </summary>
    public sealed class SqlTemporaryTableDependencyGraph
    {
        /// <summary>
        /// Gets the nodes of the dependency graph.
        /// </summary>
        public IReadOnlyList<SqlTemporaryTableDependencyGraphNode> Nodes { get; init; }
            = Array.Empty<SqlTemporaryTableDependencyGraphNode>();

        /// <summary>
        /// Gets the dependency edges of the graph.
        /// </summary>
        public IReadOnlyList<SqlTemporaryTableDependency> Dependencies { get; init; }
            = Array.Empty<SqlTemporaryTableDependency>();

        /// <summary>
        /// Gets whether the graph contains any nodes.
        /// </summary>
        public bool HasNodes => Nodes.Count > 0;
    }
}
