namespace GenerateDynamicSql.Models.Join
{
    /// <summary>
    /// Identifies the logical operator that connects a predicate node to its
    /// children or negates its child.
    /// </summary>
    public enum SqlLogicalOperator
    {
        /// <summary>
        /// No logical operator applies to this predicate node.
        /// </summary>
        None,

        /// <summary>
        /// An AND relationship.
        /// </summary>
        And,

        /// <summary>
        /// An OR relationship.
        /// </summary>
        Or,

        /// <summary>
        /// A NOT negation relationship.
        /// </summary>
        Not
    }
}
