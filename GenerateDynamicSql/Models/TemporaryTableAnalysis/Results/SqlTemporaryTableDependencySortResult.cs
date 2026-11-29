using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models.TemporaryTableAnalysis.Results
{
    /// <summary>
    /// Represents the result of sorting temporary table dependencies.
    /// </summary>
    public sealed class SqlTemporaryTableDependencySortResult
    {
        /// <summary>
        /// Gets the sorted temporary table names.
        /// </summary>
        public IReadOnlyList<string> OrderedTables { get; init; }
            = Array.Empty<string>();

        /// <summary>
        /// Gets the tables involved in dependency cycles.
        /// </summary>
        public IReadOnlyList<string> CyclicTables { get; init; }
            = Array.Empty<string>();

        /// <summary>
        /// Gets whether the dependency graph contains a cycle.
        /// </summary>
        public bool HasCycles => CyclicTables.Count > 0;

        /// <summary>
        /// Gets whether the sorting was successful.
        /// </summary>
        public bool IsValid => !HasCycles;
    }
}
