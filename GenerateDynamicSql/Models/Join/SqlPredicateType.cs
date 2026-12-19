namespace GenerateDynamicSql.Models.Join
{
    /// <summary>
    /// Identifies the broad predicate shape represented by a predicate node.
    /// </summary>
    public enum SqlPredicateType
    {
        /// <summary>
        /// The predicate type could not be determined.
        /// </summary>
        Unknown,

        /// <summary>
        /// A scalar comparison such as =, &lt;&gt;, &gt;, or &lt;.
        /// </summary>
        Comparison,

        /// <summary>
        /// An IS NULL or IS NOT NULL check.
        /// </summary>
        IsNull,

        /// <summary>
        /// A LIKE or NOT LIKE predicate.
        /// </summary>
        Like,

        /// <summary>
        /// An IN, NOT IN, or IN-subquery predicate.
        /// </summary>
        In,

        /// <summary>
        /// An EXISTS predicate.
        /// </summary>
        Exists,

        /// <summary>
        /// A quantified subquery comparison such as &gt; ALL (SELECT ...).
        /// </summary>
        SubqueryComparison,

        /// <summary>
        /// A BETWEEN or NOT BETWEEN predicate.
        /// </summary>
        Between,

        /// <summary>
        /// A full-text predicate.
        /// </summary>
        FullText,

        /// <summary>
        /// A logical group (AND, OR, or NOT) whose children carry the leaf
        /// predicate types.
        /// </summary>
        LogicalGroup,

        /// <summary>
        /// Another recognized but unclassified predicate form.
        /// </summary>
        Other
    }
}
