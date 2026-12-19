namespace GenerateDynamicSql.Models.Join
{
    /// <summary>
    /// Describes one occurrence of a parameter or variable reference in the
    /// analyzed SQL.
    /// </summary>
    public sealed class SqlParameterUsageInfo
    {
        /// <summary>
        /// Gets the identifier of the containing query scope, if available.
        /// </summary>
        public int? ScopeId { get; init; }

        /// <summary>
        /// Gets the clause containing the reference.
        /// </summary>
        public SqlAnalysisClause Clause { get; init; }
            = SqlAnalysisClause.Unknown;

        /// <summary>
        /// Gets the containing predicate identifier when the usage is part of
        /// an analyzed predicate.
        /// </summary>
        public int? PredicateId { get; init; }

        /// <summary>
        /// Gets the containing query fragment identifier when available.
        /// </summary>
        public int? FragmentId { get; init; }

        /// <summary>
        /// Gets the start offset of the reference in the script text.
        /// </summary>
        public int StartOffset { get; init; }

        /// <summary>
        /// Gets the length of the reference fragment in the script text.
        /// </summary>
        public int FragmentLength { get; init; }
    }
}
