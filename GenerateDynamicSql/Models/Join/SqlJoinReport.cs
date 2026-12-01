using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models.Join
{
    /// <summary>
    /// Represents the consolidated report of SQL JOIN analysis.
    /// </summary>
    public sealed class SqlJoinReport
    {
        /// <summary>
        /// Gets the analyzed JOIN entries.
        /// </summary>
        public IReadOnlyList<SqlJoinReportEntry> Joins { get; init; }
            = Array.Empty<SqlJoinReportEntry>();

        /// <summary>
        /// Gets the total number of JOIN operations.
        /// </summary>
        public int JoinCount => Joins.Count;

        /// <summary>
        /// Gets JOINs that are potential removal candidates.
        /// </summary>
        public IReadOnlyList<SqlJoinReportEntry> PotentialRemovalCandidates =>
            Joins.Where(x => x.IsPotentialRemovalCandidate).ToList();

        /// <summary>
        /// Gets JOINs that require manual review.
        /// </summary>
        public IReadOnlyList<SqlJoinReportEntry> JoinsRequiringManualReview =>
            Joins.Where(x => x.RequiresManualReview).ToList();

        /// <summary>
        /// Gets whether any JOIN operations were found.
        /// </summary>
        public bool HasJoins => JoinCount > 0;
    }
}
