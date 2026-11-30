using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models.TemporaryTableAnalysis
{

    /// <summary>
    /// Represents the consolidated analysis report of temporary tables.
    /// </summary>
    public sealed class SqlTemporaryTableReport
    {
        /// <summary>
        /// Gets the analysis information of all temporary tables.
        /// </summary>
        public IReadOnlyList<SqlTemporaryTableReportEntry> Tables { get; init; }
            = Array.Empty<SqlTemporaryTableReportEntry>();

        /// <summary>
        /// Gets the total number of temporary tables.
        /// </summary>
        public int TableCount => Tables.Count;

        /// <summary>
        /// Gets the number of tables with lifecycle issues.
        /// </summary>
        public int TablesWithLifecycleIssuesCount =>
            Tables.Count(x => x.HasLifecycleIssues);

        /// <summary>
        /// Gets tables that have no detected read operations.
        /// </summary>
        public IReadOnlyList<SqlTemporaryTableReportEntry> TablesWithNoReadOperations =>
            Tables.Where(x => x.HasNoReadOperations).ToList();

        /// <summary>
        /// Gets tables that have been written to but never read.
        /// </summary>
        public IReadOnlyList<SqlTemporaryTableReportEntry> TablesWrittenButNotRead =>
            Tables.Where(x => x.IsWrittenButNotRead).ToList();

        /// <summary>
        /// Gets whether the dependency graph contains cycles.
        /// </summary>
        public bool HasDependencyCycles { get; init; }

        /// <summary>
        /// Gets whether the complete analysis has no detected issues.
        /// </summary>
        public bool IsValid =>
            !HasDependencyCycles &&
            TablesWithLifecycleIssuesCount == 0;
    }

}
