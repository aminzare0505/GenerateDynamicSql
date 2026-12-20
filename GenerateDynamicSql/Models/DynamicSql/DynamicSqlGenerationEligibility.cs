namespace GenerateDynamicSql.Models.DynamicSql
{
    /// <summary>
    /// Describes the generator-level eligibility decision after applying
    /// validation, analysis-status, and execution-scope safety gates.
    /// </summary>
    public enum DynamicSqlGenerationEligibility
    {
        /// <summary>
        /// All safety gates passed and no warnings were recorded.
        /// </summary>
        Ready,

        /// <summary>
        /// All hard gates passed; only preserved-construct or preserved
        /// partial/opaque analysis warnings were recorded.
        /// </summary>
        ReadyWithWarnings,

        /// <summary>
        /// A hard gate requires manual review. No generated SQL is emitted.
        /// </summary>
        RequiresManualReview,

        /// <summary>
        /// The request, model, source correspondence, or options are invalid
        /// or an unsupported request was made. No generated SQL is emitted.
        /// </summary>
        Rejected
    }
}
