namespace GenerateDynamicSql.Models.Results.DynamicSql
{
    /// <summary>
    /// Describes the overall outcome of a Dynamic SQL generation request.
    /// </summary>
    public enum DynamicSqlGenerationStatus
    {
        /// <summary>
        /// Generation succeeded with no warnings; <c>GeneratedSql</c> is
        /// present.
        /// </summary>
        Succeeded,

        /// <summary>
        /// Generation succeeded with preserved-construct or preserved
        /// partial/opaque analysis warnings; <c>GeneratedSql</c> is present.
        /// </summary>
        SucceededWithWarnings,

        /// <summary>
        /// A hard safety gate requires manual review; no SQL is emitted.
        /// </summary>
        RequiresManualReview,

        /// <summary>
        /// The request, options, model, or source correspondence is invalid
        /// or unsupported; no SQL is emitted.
        /// </summary>
        Rejected,

        /// <summary>
        /// Assembly or output validation failed unexpectedly; no SQL is
        /// emitted.
        /// </summary>
        Failed
    }
}
