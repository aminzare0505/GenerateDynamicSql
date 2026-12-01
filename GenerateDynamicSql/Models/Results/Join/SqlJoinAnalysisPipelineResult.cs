using GenerateDynamicSql.Models.Join;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models.Results.Join
{
    /// <summary>
    /// Contains the results of the SQL JOIN analysis pipeline.
    /// </summary>
    public sealed class SqlJoinAnalysisPipelineResult
    {
        /// <summary>
        /// Gets the detailed JOIN usage analysis.
        /// </summary>
        public required SqlJoinUsageAnalysisResult Analysis { get; init; }

        /// <summary>
        /// Gets the consolidated JOIN report.
        /// </summary>
        public required SqlJoinReport Report { get; init; }
    }
}
