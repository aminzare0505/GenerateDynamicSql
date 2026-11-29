using GenerateDynamicSql.Models.TemporaryTableAnalysis;
using GenerateDynamicSql.Models.TemporaryTableAnalysis.Results;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Analysis.TemporaryTables
{
    /// <summary>
    /// Builds a dependency graph from temporary table dependency analysis results.
    /// </summary>
    public sealed class SqlTemporaryTableDependencyGraphBuilder
    {
        /// <summary>
        /// Builds a dependency graph from the specified analysis result.
        /// </summary>
        /// <param name="analysisResult">The dependency analysis result.</param>
        /// <returns>The constructed dependency graph.</returns>

        /// <summary>
        /// Builds a dependency graph from temporary table analysis
        /// and dependency analysis results.
        /// </summary>
        /// <param name="tableAnalysis">The temporary table analysis result.</param>
        /// <param name="dependencyAnalysis">The dependency analysis result.</param>
        /// <returns>The constructed dependency graph.</returns>
        public SqlTemporaryTableDependencyGraph Build(
            SqlTemporaryTableAnalysisResult tableAnalysis,
            SqlTemporaryTableDependencyAnalysisResult dependencyAnalysis)
        {
            ArgumentNullException.ThrowIfNull(tableAnalysis);
            ArgumentNullException.ThrowIfNull(dependencyAnalysis);

            var nodes = new List<SqlTemporaryTableDependencyGraphNode>();

            var tableNames = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);

            foreach (var table in tableAnalysis.Tables)
            {
                AddNode(table.Name, nodes, tableNames);
            }

            foreach (var dependency in dependencyAnalysis.Dependencies)
            {
                AddNode(dependency.SourceTable, nodes, tableNames);
                AddNode(dependency.DependentTable, nodes, tableNames);
            }

            return new SqlTemporaryTableDependencyGraph
            {
                Nodes = nodes,
                Dependencies = dependencyAnalysis.Dependencies
            };
        }


        /// <summary>
        /// Adds a table node if it does not already exist.
        /// </summary>
        /// <param name="tableName">The temporary table name.</param>
        /// <param name="nodes">The graph nodes collection.</param>
        /// <param name="tableNames">The set of existing table names.</param>
        private static void AddNode(
            string tableName,
            ICollection<SqlTemporaryTableDependencyGraphNode> nodes,
            ISet<string> tableNames)
        {
            if (!tableNames.Add(tableName))
                return;

            nodes.Add(new SqlTemporaryTableDependencyGraphNode
            {
                TableName = tableName
            });
        }
    }
}
