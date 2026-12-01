using GenerateDynamicSql.Models.TemporaryTableAnalysis;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models.Results.TemporaryTable
{

    /// <summary>
    /// Represents the result of temporary table usage analysis.
    /// </summary>
    public sealed class SqlTemporaryTableUsageAnalysisResult
    {
        /// <summary>
        /// Gets the usage information of all temporary tables.
        /// </summary>
        public IReadOnlyList<SqlTemporaryTableUsageInfo> Tables { get; init; }
            = Array.Empty<SqlTemporaryTableUsageInfo>();

        /// <summary>
        /// Gets tables that have no detected read operations.
        /// These tables are candidates for further investigation.
        /// </summary>
        public IReadOnlyList<SqlTemporaryTableUsageInfo> TablesWithNoReadOperations =>
            Tables.Where(x => x.HasNoReadOperations).ToList();
        /// <summary>
        /// Gets tables that have been written to but never read.
        /// </summary>
        public IReadOnlyList<SqlTemporaryTableUsageInfo> TablesWrittenButNotRead =>
            Tables.Where(x => x.IsWrittenButNotRead).ToList();
    }

}
