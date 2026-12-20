namespace GenerateDynamicSql.Models.DynamicSql
{
    /// <summary>
    /// Describes the severity of a Dynamic SQL generation diagnostic.
    /// </summary>
    public enum DynamicSqlDiagnosticSeverity
    {
        /// <summary>
        /// Informational diagnostic that does not affect the result status.
        /// </summary>
        Information,

        /// <summary>
        /// Preserved-construct or preserved partial/opaque analysis warning.
        /// </summary>
        Warning,

        /// <summary>
        /// Blocking diagnostic. A blocking diagnostic either rejects the
        /// request, requires manual review, or fails output validation.
        /// </summary>
        Error
    }
}
