namespace GenerateDynamicSql.Models.Join
{
    /// <summary>
    /// Describes the confidence associated with an analysis status.
    /// </summary>
    public enum SqlAnalysisConfidence
    {
        /// <summary>
        /// The analysis result is reliable within the documented limits.
        /// </summary>
        High,

        /// <summary>
        /// The analysis result is useful but has known limitations or
        /// delegated nested dependencies.
        /// </summary>
        Medium,

        /// <summary>
        /// The analysis result is conservative or incomplete and should be
        /// reviewed manually before being relied on.
        /// </summary>
        Low
    }
}
