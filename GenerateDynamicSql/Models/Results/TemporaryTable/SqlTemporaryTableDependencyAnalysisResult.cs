using GenerateDynamicSql.Models.TemporaryTableAnalysis;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models.Results.TemporaryTable
{
    /// <summary>
    /// Represents the result of temporary table dependency analysis.
    /// </summary>
    public sealed class SqlTemporaryTableDependencyAnalysisResult
    {
        /// <summary>
        /// Gets the dependencies discovered during analysis.
        /// </summary>
        public IReadOnlyList<SqlTemporaryTableDependency> Dependencies { get; init; }
            = Array.Empty<SqlTemporaryTableDependency>();

        /// <summary>
        /// Gets whether any dependencies were discovered.
        /// </summary>
        public bool HasDependencies => Dependencies.Count > 0;
    }
}
