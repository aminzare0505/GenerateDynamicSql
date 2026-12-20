namespace GenerateDynamicSql.Models.DynamicSql
{
    /// <summary>
    /// Structured diagnostic, warning, informational, or manual-review item
    /// produced by Dynamic SQL generation.
    /// </summary>
    public sealed class DynamicSqlGenerationDiagnostic
    {
        /// <summary>
        /// Gets the stable diagnostic code.
        /// </summary>
        public required string Code { get; init; }

        /// <summary>
        /// Gets the diagnostic category.
        /// </summary>
        public required DynamicSqlDiagnosticKind Kind { get; init; }

        /// <summary>
        /// Gets the diagnostic severity.
        /// </summary>
        public required DynamicSqlDiagnosticSeverity Severity { get; init; }

        /// <summary>
        /// Gets the human-readable diagnostic message.
        /// </summary>
        public required string Message { get; init; }

        /// <summary>
        /// Gets the source offset in the original script when available.
        /// </summary>
        public int? SourceOffset { get; init; }

        /// <summary>
        /// Gets the related analysis-model scope identifier when available.
        /// </summary>
        public int? ScopeId { get; init; }

        /// <summary>
        /// Gets the related analysis-model predicate identifier when
        /// available.
        /// </summary>
        public int? PredicateId { get; init; }

        /// <summary>
        /// Gets the related analysis-model fragment identifier when available.
        /// </summary>
        public int? FragmentId { get; init; }

        /// <summary>
        /// Gets the related parameter or variable name when available.
        /// </summary>
        public string? ParameterName { get; init; }

        /// <summary>
        /// Gets the SQL construct or model element name when available.
        /// </summary>
        public string? ConstructName { get; init; }

        /// <summary>
        /// Gets whether this diagnostic is a blocking manual-review
        /// requirement.
        /// </summary>
        public bool RequiresManualReview { get; init; }
    }
}
