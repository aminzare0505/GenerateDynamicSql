using GenerateDynamicSql.Models.TemporaryTableAnalysis;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models.Results.TemporaryTable
{
    /// <summary>
    /// Contains the results of temporary table lifecycle analysis.
    /// </summary>
    public sealed class SqlTemporaryTableLifecycleResult
    {
        /// <summary>
        /// Gets the detected lifecycle issues.
        /// </summary>
        public IReadOnlyList<SqlTemporaryTableLifecycleIssue> Issues { get; init; }
            = Array.Empty<SqlTemporaryTableLifecycleIssue>();

        /// <summary>
        /// Gets a value indicating whether lifecycle analysis found no issues.
        /// </summary>
        public bool IsValid => Issues.Count == 0;
    }
}
