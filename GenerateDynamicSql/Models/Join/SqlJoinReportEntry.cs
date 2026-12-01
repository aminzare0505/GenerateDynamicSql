using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models.Join
{
    /// <summary>
    /// Represents a consolidated report entry for a SQL JOIN.
    /// </summary>
    public sealed class SqlJoinReportEntry
    {
        /// <summary>
        /// Gets the joined table name.
        /// </summary>
        public required string TableName { get; init; }

        /// <summary>
        /// Gets the table alias.
        /// </summary>
        public string? Alias { get; init; }

        /// <summary>
        /// Gets the JOIN type.
        /// </summary>
        public SqlJoinType JoinType { get; init; }

        /// <summary>
        /// Gets whether the JOIN has an ON condition.
        /// </summary>
        public bool HasJoinCondition { get; init; }

        /// <summary>
        /// Gets whether the table is used in SELECT.
        /// </summary>
        public bool IsUsedInSelect { get; init; }

        /// <summary>
        /// Gets whether the table is used in WHERE.
        /// </summary>
        public bool IsUsedInWhere { get; init; }

        /// <summary>
        /// Gets whether the table is used in another JOIN condition.
        /// </summary>
        public bool IsUsedInOtherJoin { get; init; }

        /// <summary>
        /// Gets whether the table is used in GROUP BY.
        /// </summary>
        public bool IsUsedInGroupBy { get; init; }

        /// <summary>
        /// Gets whether the table is used in HAVING.
        /// </summary>
        public bool IsUsedInHaving { get; init; }

        /// <summary>
        /// Gets whether the table is used in ORDER BY.
        /// </summary>
        public bool IsUsedInOrderBy { get; init; }

        /// <summary>
        /// Gets whether the table is used elsewhere.
        /// </summary>
        public bool IsUsedElsewhere { get; init; }

        /// <summary>
        /// Gets whether the table has any detected usage.
        /// </summary>
        public bool IsUsed =>
            IsUsedInSelect ||
            IsUsedInWhere ||
            IsUsedInOtherJoin ||
            IsUsedInGroupBy ||
            IsUsedInHaving ||
            IsUsedInOrderBy ||
            IsUsedElsewhere;

        /// <summary>
        /// Gets whether the JOIN can potentially multiply result rows.
        /// </summary>
        public bool CanMultiplyRows { get; init; }

        /// <summary>
        /// Gets whether the JOIN can filter rows from the left input.
        /// </summary>
        public bool CanFilterLeftRows { get; init; }

        /// <summary>
        /// Gets whether the query uses DISTINCT.
        /// </summary>
        public bool QueryUsesDistinct { get; init; }

        /// <summary>
        /// Gets whether the query uses aggregate functions.
        /// </summary>
        public bool QueryUsesAggregates { get; init; }

        /// <summary>
        /// Gets whether the query uses TOP.
        /// </summary>
        public bool QueryUsesTop { get; init; }

        /// <summary>
        /// Gets whether the JOIN is a potential removal candidate.
        /// </summary>
        public bool IsPotentialRemovalCandidate => !IsUsed;
        public bool IsDerivedTable { get; init; }

        public bool IsCorrelatedDerivedTable { get; init; }

        public IReadOnlyList<string> ReferencedOuterAliases { get; init; }
            = Array.Empty<string>();

        public bool CorrelationAnalysisPerformed { get; init; }
        /// <summary>
        /// Gets whether the JOIN requires manual review before removal.
        /// </summary>
        public bool RequiresManualReview =>
            !IsUsed &&
            (
                !HasJoinCondition ||
                CanMultiplyRows ||
                CanFilterLeftRows ||
                QueryUsesDistinct ||
                QueryUsesAggregates ||
                QueryUsesTop
            );
    }
}
