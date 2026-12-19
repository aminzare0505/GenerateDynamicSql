namespace GenerateDynamicSql.Models.Join
{
    /// <summary>
    /// Describes how completely a part of the SQL analysis could be performed.
    /// A limitation in one scope, JOIN, or predicate does not invalidate
    /// reliable analysis results elsewhere.
    /// </summary>
    public enum SqlAnalysisStatus
    {
        /// <summary>
        /// The analysis status could not be determined.
        /// </summary>
        Unknown,

        /// <summary>
        /// The analyzed element was processed using recognized structure and
        /// no ambiguity or unsupported construct was detected.
        /// </summary>
        FullyAnalyzed,

        /// <summary>
        /// The analyzed element was processed partially, for example because
        /// a nested dependency is analyzed in a separate scope or because a
        /// construct is only conservatively understood.
        /// </summary>
        PartiallyAnalyzed,

        /// <summary>
        /// The analyzed element contains ambiguous references, such as
        /// unqualified columns, that prevent reliable attribution.
        /// </summary>
        Ambiguous,

        /// <summary>
        /// The analyzed element uses a construct whose semantics are not fully
        /// modeled (for example MERGE), so conclusions that depend on it must
        /// be reviewed manually.
        /// </summary>
        RequiresManualReview,

        /// <summary>
        /// The analyzed element uses a construct that is not supported by the
        /// current analyzer.
        /// </summary>
        Unsupported
    }
}
