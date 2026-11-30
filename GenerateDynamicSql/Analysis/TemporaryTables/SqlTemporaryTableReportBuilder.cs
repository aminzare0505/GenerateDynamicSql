using GenerateDynamicSql.Models.TemporaryTableAnalysis;
using GenerateDynamicSql.Models.TemporaryTableAnalysis.Results;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Analysis.TemporaryTables
{

    /// <summary>
    /// Builds a consolidated report from temporary table analysis results.
    /// </summary>
    public sealed class SqlTemporaryTableReportBuilder
    {
        /// <summary>
        /// Builds a consolidated temporary table report.
        /// </summary>
        /// <param name="tableAnalysis">The temporary table analysis result.</param>
        /// <param name="dependencyAnalysis">The dependency analysis result.</param>
        /// <param name="graph">The temporary table dependency graph.</param>
        /// <param name="usageAnalysis">The temporary table usage result.</param>
        /// <param name="lifecycleAnalysis">The lifecycle analysis result.</param>
        /// <param name="sorting">The dependency sorting result.</param>
        /// <returns>The consolidated temporary table report.</returns>
        public SqlTemporaryTableReport Build(
            SqlTemporaryTableAnalysisResult tableAnalysis,
            SqlTemporaryTableDependencyAnalysisResult dependencyAnalysis,
            SqlTemporaryTableDependencyGraph graph,
            SqlTemporaryTableUsageAnalysisResult usageAnalysis,
            SqlTemporaryTableLifecycleResult lifecycleAnalysis,
            SqlTemporaryTableDependencySortResult sorting)
        {
            ArgumentNullException.ThrowIfNull(tableAnalysis);
            ArgumentNullException.ThrowIfNull(dependencyAnalysis);
            ArgumentNullException.ThrowIfNull(graph);
            ArgumentNullException.ThrowIfNull(usageAnalysis);
            ArgumentNullException.ThrowIfNull(lifecycleAnalysis);
            ArgumentNullException.ThrowIfNull(sorting);

            var tableInfoLookup = tableAnalysis.Tables.ToDictionary(
                x => x.Name,
                StringComparer.OrdinalIgnoreCase);

            var usageLookup = usageAnalysis.Tables.ToDictionary(
                x => x.TableName,
                StringComparer.OrdinalIgnoreCase);

            var lifecycleLookup = lifecycleAnalysis.Issues
                .GroupBy(
                    x => x.TableName,
                    StringComparer.OrdinalIgnoreCase)
                .ToDictionary(
                    x => x.Key,
                    x => (IReadOnlyList<SqlTemporaryTableLifecycleIssue>)
                        x.ToList(),
                    StringComparer.OrdinalIgnoreCase);

            var entries = new List<SqlTemporaryTableReportEntry>();

            foreach (var node in graph.Nodes)
            {
                var tableName = node.TableName;

                tableInfoLookup.TryGetValue(tableName, out var tableInfo);
                usageLookup.TryGetValue(tableName, out var usageInfo);

                lifecycleLookup.TryGetValue(
                    tableName,
                    out var lifecycleIssues);

                var dependencies = dependencyAnalysis.Dependencies
                    .Where(x => string.Equals(
                        x.DependentTable,
                        tableName,
                        StringComparison.OrdinalIgnoreCase))
                    .Select(x => x.SourceTable)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                var dependents = dependencyAnalysis.Dependencies
                    .Where(x => string.Equals(
                        x.SourceTable,
                        tableName,
                        StringComparison.OrdinalIgnoreCase))
                    .Select(x => x.DependentTable)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                entries.Add(new SqlTemporaryTableReportEntry
                {
                    TableName = tableName,

                    IsCreated = tableInfo?.IsCreated ?? false,
                    IsDropped = tableInfo?.IsDropped ?? false,
                    ReferenceCount = tableInfo?.ReferenceCount ?? 0,

                    IsRead = usageInfo?.IsRead ?? false,
                    IsWritten = usageInfo?.IsWritten ?? false,

                    ReadReferenceCount =
                        usageInfo?.ReadReferenceCount ?? 0,

                    WriteReferenceCount =
                        usageInfo?.WriteReferenceCount ?? 0,

                    DependsOn = dependencies,
                    Dependents = dependents,

                    LifecycleIssues = lifecycleIssues
                        ?? Array.Empty<SqlTemporaryTableLifecycleIssue>()
                });
            }

            return new SqlTemporaryTableReport
            {
                Tables = entries,
                HasDependencyCycles = sorting.HasCycles
            };
        }
    }

}
