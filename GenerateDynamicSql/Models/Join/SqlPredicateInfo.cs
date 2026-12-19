namespace GenerateDynamicSql.Models.Join
{
    /// <summary>
    /// Describes a boolean predicate node and its logical relationship to
    /// other predicates. Leaf and group nodes expose fragment metadata for
    /// future Dynamic SQL and C# code generators.
    /// </summary>
    public sealed class SqlPredicateInfo
    {
        /// <summary>
        /// Gets the unique predicate identifier within the analysis result.
        /// </summary>
        public int PredicateId { get; init; }

        /// <summary>
        /// Gets the identifier of the parent predicate node, or null for a
        /// top-level predicate.
        /// </summary>
        public int? ParentPredicateId { get; init; }

        /// <summary>
        /// Gets the identifier of the containing query scope, if available.
        /// </summary>
        public int? ScopeId { get; init; }

        /// <summary>
        /// Gets the predicate type.
        /// </summary>
        public SqlPredicateType PredicateType { get; init; }
            = SqlPredicateType.Unknown;

        /// <summary>
        /// Gets the logical operator connecting this node to its children or
        /// negating its child.
        /// </summary>
        public SqlLogicalOperator LogicalOperator { get; init; }
            = SqlLogicalOperator.None;

        /// <summary>
        /// Gets whether this node is a NOT negation.
        /// </summary>
        public bool IsNegated { get; init; }

        /// <summary>
        /// Gets the fragment metadata for this predicate.
        /// </summary>
        public required SqlQueryFragmentInfo Fragment { get; init; }
    }
}
