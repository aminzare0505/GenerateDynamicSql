using GenerateDynamicSql.Analysis.TemporaryTables;
using GenerateDynamicSql.Builders;
using GenerateDynamicSql.Models.Results.TemporaryTable;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Pipelines
{

    /// <summary>
    /// Coordinates temporary table dependency analysis,
    /// graph construction, and dependency sorting.
    /// </summary>
    public sealed class SqlTemporaryTableDependencyPipeline
    {
        private readonly SqlTemporaryTableDependencyAnalyzer _analyzer;
        private readonly SqlTemporaryTableDependencyGraphBuilder _graphBuilder;
        private readonly SqlTemporaryTableDependencySorter _sorter;
        private readonly SqlTemporaryTableAnalyzer _tableAnalyzer;
        private readonly SqlTemporaryTableUsageAnalyzer _usageAnalyzer;
        private readonly SqlTemporaryTableLifecycleAnalyzer _lifecycleAnalyzer;
        private readonly SqlTemporaryTableReportBuilder _reportBuilder;
        /// <summary>
        /// Initializes a new instance of the pipeline.
        /// </summary>
        public SqlTemporaryTableDependencyPipeline()
        {
            _analyzer = new SqlTemporaryTableDependencyAnalyzer();
            _graphBuilder = new SqlTemporaryTableDependencyGraphBuilder();
            _sorter = new SqlTemporaryTableDependencySorter();
            _tableAnalyzer = new SqlTemporaryTableAnalyzer();
            _usageAnalyzer = new SqlTemporaryTableUsageAnalyzer();
            _lifecycleAnalyzer = new SqlTemporaryTableLifecycleAnalyzer();
            _reportBuilder = new SqlTemporaryTableReportBuilder();
        }

        /// <summary>
        /// Analyzes temporary table dependencies and builds
        /// a sorted dependency graph.
        /// </summary>
        /// <param name="fragment">The SQL fragment to analyze.</param>
        /// <returns>The complete dependency analysis result.</returns>
        public SqlTemporaryTableDependencyPipelineResult Analyze(
            TSqlFragment fragment)
        {
            ArgumentNullException.ThrowIfNull(fragment);

            // Step 1: Analyze temporary table dependencies.
            var analysisResult = _analyzer.Analyze(fragment);
            var tableAnalysis = _tableAnalyzer.Analyze(fragment);
            var usageResult = _usageAnalyzer.Analyze(tableAnalysis);

            var lifecycleResult = _lifecycleAnalyzer.Analyze(tableAnalysis.Events);
            // Step 2: Build the dependency graph.
            var graph = _graphBuilder.Build(tableAnalysis,analysisResult);
            // Step 3: Sort dependencies and detect cycles.
            var sortingResult = _sorter.Sort(graph);

            var report = _reportBuilder.Build(
     tableAnalysis,
     analysisResult,
     graph,
     usageResult,
     lifecycleResult,
     sortingResult);

            return new SqlTemporaryTableDependencyPipelineResult
            {
                Analysis = analysisResult,
                Graph = graph,
                Sorting = sortingResult,
                Usage = usageResult,
                Lifecycle = lifecycleResult,
                Report = report
            };
        }
    }

}
