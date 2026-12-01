using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models.Join
{
    /// <summary>
    /// Contains usage information about a SQL JOIN.
    /// </summary>
    public sealed class SqlJoinInfo
    {
        /// <summary>
        /// Gets the joined table name.
        /// </summary>
        public required string TableName { get; init; }

        /// <summary>
        /// Gets the table alias, if available.
        /// </summary>
        public string? Alias { get; init; }

        /// <summary>
        /// Gets the JOIN type.
        /// </summary>
        public SqlJoinType JoinType { get; init; }
            = SqlJoinType.Unknown;

        /// <summary>
        /// Gets whether the joined table is referenced in the SELECT clause.
        /// </summary>
        public bool IsUsedInSelect { get; init; }

        /// <summary>
        /// Gets whether the joined table is referenced in WHERE conditions.
        /// </summary>
        public bool IsUsedInWhere { get; init; }

        /// <summary>
        /// Gets whether the joined table is referenced in another JOIN condition.
        /// </summary>
        public bool IsUsedInOtherJoin { get; init; }

        /// <summary>
        /// Gets whether the joined table is referenced in GROUP BY.
        /// </summary>
        public bool IsUsedInGroupBy { get; init; }

        /// <summary>
        /// Gets whether the joined table is referenced in HAVING.
        /// </summary>
        public bool IsUsedInHaving { get; init; }

        /// <summary>
        /// Gets whether the joined table is referenced in ORDER BY.
        /// </summary>
        public bool IsUsedInOrderBy { get; init; }

        /// <summary>
        /// Gets whether the joined table is referenced in other query expressions.
        /// </summary>
        public bool IsUsedElsewhere { get; init; }

        /// <summary>
        /// Gets whether the joined table has any detected usage.
        /// </summary>
        /// /// <summary>
        /// Gets whether the JOIN has an ON condition.
        /// </summary>
        public bool HasJoinCondition { get; init; }
        /// <summary>
        /// Gets whether the JOIN can potentially multiply result rows.
        /// </summary>
        public bool CanMultiplyRows { get; init; }

        /// <summary>
        /// Gets whether the JOIN type can filter rows from the left input.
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
        //public bool RequiresManualReview =>
        //    !IsUsed &&
        //    (
        //        CanMultiplyRows ||
        //        CanFilterLeftRows ||
        //        QueryUsesDistinct ||
        //        QueryUsesAggregates ||
        //        QueryUsesTop
        //    );
        /// <summary>
        /// Gets whether the JOIN is a potential removal candidate based on usage analysis.
        /// This does not guarantee that removing the JOIN is safe.
        /// </summary>
        public bool IsPotentialRemovalCandidate => !IsUsed;
        /// <summary>
        /// Indicates whether the joined source is a derived table.
        /// </summary>
        public bool IsDerivedTable { get; init; }


        /// <summary>
        /// Indicates whether the joined source is a correlated derived table.
        /// </summary>
        public bool IsCorrelatedDerivedTable { get; init; }

        /// <summary>
        /// Gets the aliases from the outer query referenced by the derived table.
        /// </summary>
        public IReadOnlyList<string> ReferencedOuterAliases { get; init; }
            = Array.Empty<string>();

        /// <summary>
        /// Indicates whether correlation analysis was performed.
        /// </summary>
        public bool CorrelationAnalysisPerformed { get; init; }

        public bool IsUsed =>
            IsUsedInSelect ||
            IsUsedInWhere ||
            IsUsedInOtherJoin ||
            IsUsedInGroupBy ||
            IsUsedInHaving ||
            IsUsedInOrderBy ||
            IsUsedElsewhere;
    }
}
