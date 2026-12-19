using GenerateDynamicSql.Models.Join;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models.Results.Join
{
    /// <summary>
    /// Contains the results of SQL JOIN usage analysis.
    /// </summary>
    public sealed class SqlJoinUsageAnalysisResult
    {
        /// <summary>
        /// Gets the analyzed JOIN operations.
        /// </summary>
        public IReadOnlyList<SqlJoinInfo> Joins { get; init; }
            = Array.Empty<SqlJoinInfo>();

        /// <summary>
        /// Gets the analyzed UPDATE and DELETE statements, including their
        /// targets and SET clause information.
        /// </summary>
        public IReadOnlyList<SqlDataModificationInfo> DataModifications { get; init; }
            = Array.Empty<SqlDataModificationInfo>();

        /// <summary>
        /// Gets the query and data-modification scopes discovered during
        /// analysis. Scope identifiers are unique within this result.
        /// </summary>
        public IReadOnlyList<SqlQueryScopeInfo> QueryScopes { get; init; }
            = Array.Empty<SqlQueryScopeInfo>();

        /// <summary>
        /// Gets the predicate nodes discovered in WHERE, HAVING, and JOIN ON
        /// conditions. Predicate identifiers are unique within this result.
        /// </summary>
        public IReadOnlyList<SqlPredicateInfo> Predicates { get; init; }
            = Array.Empty<SqlPredicateInfo>();

        /// <summary>
        /// Gets the reusable SQL fragments discovered during analysis.
        /// Fragment identifiers are unique within this result.
        /// </summary>
        public IReadOnlyList<SqlQueryFragmentInfo> Fragments { get; init; }
            = Array.Empty<SqlQueryFragmentInfo>();

        /// <summary>
        /// Gets the parameters and local variables discovered or referenced
        /// during analysis.
        /// </summary>
        public IReadOnlyList<SqlParameterAnalysisInfo> Parameters { get; init; }
            = Array.Empty<SqlParameterAnalysisInfo>();

        /// <summary>
        /// Gets JOINs whose tables have no detected usage outside their own JOIN condition.
        /// </summary>
        public IReadOnlyList<SqlJoinInfo> PotentiallyUnusedJoins =>
            Joins.Where(x => !x.IsUsed).ToList();

        /// <summary>
        /// Gets whether any JOIN operations were found.
        /// </summary>
        public bool HasJoins => Joins.Count > 0;

        /// <summary>
        /// Gets whether any UPDATE or DELETE statements were analyzed.
        /// </summary>
        public bool HasDataModifications => DataModifications.Count > 0;
    }
}
