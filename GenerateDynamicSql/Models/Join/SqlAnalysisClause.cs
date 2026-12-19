namespace GenerateDynamicSql.Models.Join
{
    /// <summary>
    /// Identifies the SQL clause in which a predicate, fragment, or parameter
    /// reference occurs.
    /// </summary>
    public enum SqlAnalysisClause
    {
        /// <summary>
        /// The clause is not recognized or not applicable.
        /// </summary>
        Unknown,

        /// <summary>
        /// A SELECT list expression.
        /// </summary>
        Select,

        /// <summary>
        /// A WHERE predicate.
        /// </summary>
        Where,

        /// <summary>
        /// A JOIN ON condition.
        /// </summary>
        JoinOn,

        /// <summary>
        /// A GROUP BY expression.
        /// </summary>
        GroupBy,

        /// <summary>
        /// A HAVING predicate.
        /// </summary>
        Having,

        /// <summary>
        /// An ORDER BY expression.
        /// </summary>
        OrderBy,

        /// <summary>
        /// An UPDATE SET right-hand side expression.
        /// </summary>
        Set,

        /// <summary>
        /// Another clause not represented by a specific value.
        /// </summary>
        Other
    }
}
