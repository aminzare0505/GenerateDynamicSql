namespace GenerateDynamicSql.Models.Join
{
    /// <summary>
    /// Describes an independent SQL fragment, such as a predicate expression
    /// that can be reused as a fragment boundary by a future generator.
    /// </summary>
    public sealed class SqlQueryFragmentInfo
    {
        /// <summary>
        /// Gets the unique fragment identifier within the analysis result.
        /// </summary>
        public int FragmentId { get; init; }

        /// <summary>
        /// Gets the identifier of the containing query scope, if available.
        /// </summary>
        public int? ScopeId { get; init; }

        /// <summary>
        /// Gets the SQL clause containing the fragment.
        /// </summary>
        public SqlAnalysisClause Clause { get; init; }
            = SqlAnalysisClause.Unknown;

        /// <summary>
        /// Gets the generated SQL text for the fragment when available.
        /// </summary>
        public string Text { get; init; } = string.Empty;

        /// <summary>
        /// Gets the start offset of the fragment in the analyzed script.
        /// </summary>
        public int StartOffset { get; init; }

        /// <summary>
        /// Gets the length of the fragment in the analyzed script.
        /// </summary>
        public int FragmentLength { get; init; }

        /// <summary>
        /// Gets the directly referenced columns in the fragment, formatted as
        /// dotted names. References inside nested query scopes are analyzed
        /// in those child scopes instead.
        /// </summary>
        public IReadOnlyList<string> ReferencedColumns { get; init; }
            = Array.Empty<string>();

        /// <summary>
        /// Gets the parameters or variables directly referenced in the
        /// fragment. References inside nested query scopes are analyzed in
        /// those child scopes instead.
        /// </summary>
        public IReadOnlyList<string> ReferencedParameters { get; init; }
            = Array.Empty<string>();

        /// <summary>
        /// Gets whether the fragment contains single-part regular column
        /// references that cannot be attributed by qualifier.
        /// </summary>
        public bool HasUnqualifiedColumnReferences { get; init; }

        /// <summary>
        /// Gets whether the fragment matches the conservative optional
        /// predicate pattern of a parameter null check ORed with a predicate
        /// that references the same parameter. This is a candidate signal,
        /// not an instruction to remove the fragment.
        /// </summary>
        public bool CanBecomeOptional { get; init; }

        /// <summary>
        /// Gets the analysis status of this fragment.
        /// </summary>
        public SqlAnalysisStatus AnalysisStatus { get; init; }
            = SqlAnalysisStatus.Unknown;

        /// <summary>
        /// Gets the confidence associated with the analysis status.
        /// </summary>
        public SqlAnalysisConfidence AnalysisConfidence { get; init; }
            = SqlAnalysisConfidence.Medium;
    }
}
