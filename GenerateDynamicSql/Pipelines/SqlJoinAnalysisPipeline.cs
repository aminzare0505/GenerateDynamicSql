using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Pipelines
{
    using GenerateDynamicSql.Analysis.Join;
    using GenerateDynamicSql.Builders;
    using GenerateDynamicSql.Models.Results.Join;
    using Microsoft.SqlServer.TransactSql.ScriptDom;

    /// <summary>
    /// Executes the SQL JOIN analysis pipeline.
    /// </summary>
    public sealed class SqlJoinAnalysisPipeline
    {
        private readonly SqlJoinUsageAnalyzer _analyzer;
        private readonly SqlJoinReportBuilder _reportBuilder;

        /// <summary>
        /// Initializes a new instance of the pipeline.
        /// </summary>
        public SqlJoinAnalysisPipeline()
        {
            _analyzer = new SqlJoinUsageAnalyzer();
            _reportBuilder = new SqlJoinReportBuilder();
        }

        /// <summary>
        /// Analyzes JOIN operations in a SQL fragment.
        /// </summary>
        /// <param name="fragment">The SQL fragment to analyze.</param>
        /// <returns>The JOIN analysis and consolidated report.</returns>
        public SqlJoinAnalysisPipelineResult Analyze(
            TSqlFragment fragment)
        {
            ArgumentNullException.ThrowIfNull(fragment);

            var analysis = _analyzer.Analyze(fragment);

            var report = _reportBuilder.Build(analysis);

            return new SqlJoinAnalysisPipelineResult
            {
                Analysis = analysis,
                Report = report
            };
        }
    }
}
