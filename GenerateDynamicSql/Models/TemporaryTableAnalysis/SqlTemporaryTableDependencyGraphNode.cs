using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models.TemporaryTableAnalysis
{
    /// <summary>
    /// Represents a node in the temporary table dependency graph.
    /// </summary>
    public sealed class SqlTemporaryTableDependencyGraphNode
    {
        /// <summary>
        /// Gets the name of the temporary table.
        /// </summary>
        public required string TableName { get; init; }
    }
}
