namespace GenerateDynamicSql.Models.DynamicSql
{
    /// <summary>
    /// Identifies the category of a Dynamic SQL generation diagnostic.
    /// </summary>
    public enum DynamicSqlDiagnosticKind
    {
        /// <summary>
        /// Request, option, source-correspondence, or analysis-model
        /// validation failure.
        /// </summary>
        Validation,

        /// <summary>
        /// Eligibility or execution-scope gate outcome.
        /// </summary>
        Eligibility,

        /// <summary>
        /// A construct that is not supported by the preservation-only
        /// generator.
        /// </summary>
        UnsupportedConstruct,

        /// <summary>
        /// A construct or condition that requires manual review before the
        /// procedure can be converted.
        /// </summary>
        ManualReview,

        /// <summary>
        /// Parameter declaration, binding, type, or closure issue.
        /// </summary>
        ParameterSafety,

        /// <summary>
        /// Assembly of the generated script failed.
        /// </summary>
        Assembly,

        /// <summary>
        /// Validation of the generated output script or embedded SQL failed.
        /// </summary>
        OutputValidation,

        /// <summary>
        /// An unexpected internal generation error occurred.
        /// </summary>
        Internal
    }
}
