using GenerateDynamicSql.Models.Join;
using GenerateDynamicSql.Models.Results.Join;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Builders
{
    /// <summary>
    /// Builds a consolidated report from JOIN usage analysis.
    /// </summary>
    public sealed class SqlJoinReportBuilder
    {
        /// <summary>
        /// Builds a JOIN report.
        /// </summary>
        /// <param name="analysis">The JOIN usage analysis result.</param>
        /// <returns>The consolidated JOIN report.</returns>
        public SqlJoinReport Build(
            SqlJoinUsageAnalysisResult analysis)
        {
            ArgumentNullException.ThrowIfNull(analysis);

            var entries = analysis.Joins
                .Select(join => new SqlJoinReportEntry
                {
                    TableName = join.TableName,
                    Alias = join.Alias,
                    TableIdentifiers = join.TableIdentifiers,
                    JoinType = join.JoinType,

                    HasJoinCondition = join.HasJoinCondition,

                    IsUsedInSelect = join.IsUsedInSelect,
                    IsUsedInWhere = join.IsUsedInWhere,
                    IsUsedInOtherJoin = join.IsUsedInOtherJoin,
                    IsUsedInGroupBy = join.IsUsedInGroupBy,
                    IsUsedInHaving = join.IsUsedInHaving,
                    IsUsedInOrderBy = join.IsUsedInOrderBy,
                    IsUsedInSet = join.IsUsedInSet,
                    HasUnqualifiedColumnReferences =
                        join.HasUnqualifiedColumnReferences,
                    IsUsedElsewhere = join.IsUsedElsewhere,

                    StatementKind = join.StatementKind,
                    IsDmlTarget = join.IsDmlTarget,
                    DmlTargetTableName = join.DmlTargetTableName,
                    DmlTargetAlias = join.DmlTargetAlias,

                    CanMultiplyRows = join.CanMultiplyRows,
                    CanFilterLeftRows = join.CanFilterLeftRows,

                    ScopeId = join.ScopeId,
                    TableSourceKind = join.TableSourceKind,
                    AnalysisStatus = join.AnalysisStatus,
                    AnalysisConfidence = join.AnalysisConfidence,

                    QueryUsesDistinct = join.QueryUsesDistinct,
                    QueryUsesAggregates = join.QueryUsesAggregates,
                    IsDerivedTable = join.IsDerivedTable,

                    IsCorrelatedDerivedTable = join.IsCorrelatedDerivedTable,

                    ReferencedOuterAliases = join.ReferencedOuterAliases,

                    CorrelationAnalysisPerformed = join.CorrelationAnalysisPerformed,
                    QueryUsesTop = join.QueryUsesTop
                })
                .ToList();

            return new SqlJoinReport
            {
                Joins = entries
            };
        }
    }
}
