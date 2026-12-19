namespace GenerateDynamicSql.Models.Join
{
    /// <summary>
    /// Describes a query or data-modification scope and its relationship to
    /// nested scopes. Scope identifiers are unique within one analysis result.
    /// </summary>
    public sealed class SqlQueryScopeInfo
    {
        /// <summary>
        /// Gets the unique identifier of this scope within the analysis result.
        /// </summary>
        public int ScopeId { get; init; }

        /// <summary>
        /// Gets the identifier of the enclosing scope, or null for a root
        /// scope or when the parent could not be determined.
        /// </summary>
        public int? ParentScopeId { get; init; }

        /// <summary>
        /// Gets the query scope kind.
        /// </summary>
        public SqlQueryScopeKind QueryKind { get; init; }
            = SqlQueryScopeKind.Unknown;

        /// <summary>
        /// Gets the start offset of the scope's root specification in the
        /// analyzed script.
        /// </summary>
        public int StartOffset { get; init; }

        /// <summary>
        /// Gets the length of the scope's root specification in the analyzed
        /// script.
        /// </summary>
        public int FragmentLength { get; init; }

        /// <summary>
        /// Gets the containing statement kind.
        /// </summary>
        public SqlStatementKind StatementKind { get; init; }
            = SqlStatementKind.Unknown;

        /// <summary>
        /// Gets the table sources declared in this scope, excluding tables
        /// declared only inside nested query scopes.
        /// </summary>
        public IReadOnlyList<SqlScopeTableInfo> Tables { get; init; }
            = Array.Empty<SqlScopeTableInfo>();

        /// <summary>
        /// Gets the exposed names collected for this scope (aliases, and base
        /// and schema-qualified names for unaliased named tables).
        /// </summary>
        public IReadOnlyList<string> Aliases { get; init; }
            = Array.Empty<string>();

        /// <summary>
        /// Gets the enclosing-scope exposed names directly referenced by
        /// column references in this scope when they are not defined by this
        /// scope. References inside nested scopes are attributed to those
        /// nested scopes and are not propagated transitively.
        /// </summary>
        public IReadOnlyList<string> OuterReferencedAliases { get; init; }
            = Array.Empty<string>();

        /// <summary>
        /// Gets the identifiers of directly nested scopes.
        /// </summary>
        public IReadOnlyList<int> ChildScopeIds { get; init; }
            = Array.Empty<int>();

        /// <summary>
        /// Gets the analysis status of this scope.
        /// </summary>
        public SqlAnalysisStatus AnalysisStatus { get; init; }
            = SqlAnalysisStatus.Unknown;

        /// <summary>
        /// Gets the confidence associated with the analysis status.
        /// </summary>
        public SqlAnalysisConfidence AnalysisConfidence { get; init; }
            = SqlAnalysisConfidence.Medium;

        /// <summary>
        /// Gets whether this scope has nested child scopes.
        /// </summary>
        public bool HasChildScopes => ChildScopeIds.Count > 0;

        /// <summary>
        /// Gets whether this query scope uses DISTINCT.
        /// </summary>
        public bool QueryUsesDistinct { get; init; }

        /// <summary>
        /// Gets whether this query scope uses recognized aggregate
        /// functions.
        /// </summary>
        public bool QueryUsesAggregates { get; init; }

        /// <summary>
        /// Gets whether this query scope uses TOP.
        /// </summary>
        public bool QueryUsesTop { get; init; }
    }
}
