using GenerateDynamicSql.Models.TemporaryTableAnalysis;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models.Results.TemporaryTable
{
    /// <summary>
    /// Represents the complete result of temporary table dependency analysis.
    /// </summary>
    public sealed class SqlTemporaryTableDependencyPipelineResult
    {
        /// <summary>
        /// Gets the dependency analysis result.
        /// </summary>
        public required SqlTemporaryTableDependencyAnalysisResult Analysis { get; init; }

        /// <summary>
        /// Gets the constructed dependency graph.
        /// </summary>
        public required SqlTemporaryTableDependencyGraph Graph { get; init; }

        /// <summary>
        /// Gets the dependency sorting result.
        /// </summary>
        public required SqlTemporaryTableDependencySortResult Sorting { get; init; }

        /// <summary>
        /// Gets whether the dependency analysis can be processed
        /// without unresolved dependency cycles.
        /// </summary>
        public bool IsValid => Sorting.IsValid;
        /// <summary>
        /// Gets the temporary table usage analysis result.
        /// </summary>
        public required SqlTemporaryTableUsageAnalysisResult Usage { get; init; }
        /// <summary>
        /// Gets the temporary table lifecycle analysis result.
        /// </summary>
        public required SqlTemporaryTableLifecycleResult Lifecycle { get; init; }
        /// <summary>
        /// Gets the consolidated temporary table analysis report.
        /// </summary>
        public required SqlTemporaryTableReport Report { get; init; }

    }
}
