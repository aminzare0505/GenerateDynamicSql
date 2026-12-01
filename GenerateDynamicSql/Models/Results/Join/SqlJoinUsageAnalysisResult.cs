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
        /// Gets JOINs whose tables have no detected usage outside their own JOIN condition.
        /// </summary>
        public IReadOnlyList<SqlJoinInfo> PotentiallyUnusedJoins =>
            Joins.Where(x => !x.IsUsed).ToList();

        /// <summary>
        /// Gets whether any JOIN operations were found.
        /// </summary>
        public bool HasJoins => Joins.Count > 0;
    }
}
