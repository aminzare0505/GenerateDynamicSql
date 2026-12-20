using GenerateDynamicSql.Models.DynamicSql;

namespace GenerateDynamicSql.Models.Results.DynamicSql
{
    /// <summary>
    /// Result of preservation-only Dynamic SQL generation. Generated SQL is
    /// present only when <see cref="Status"/> is
    /// <see cref="DynamicSqlGenerationStatus.Succeeded"/> or
    /// <see cref="DynamicSqlGenerationStatus.SucceededWithWarnings"/>.
    /// </summary>
    public sealed class DynamicSqlGenerationResult
    {
        /// <summary>
        /// Gets the overall generation status.
        /// </summary>
        public required DynamicSqlGenerationStatus Status { get; init; }

        /// <summary>
        /// Gets the generator-level eligibility decision.
        /// </summary>
        public required DynamicSqlGenerationEligibility Eligibility { get; init; }

        /// <summary>
        /// Gets the complete generated procedure script, or
        /// <see langword="null"/> when generation did not succeed.
        /// </summary>
        public string? GeneratedSql { get; init; }

        /// <summary>
        /// Gets the planned/declared <c>sys.sp_executesql</c> parameters for a
        /// successful result; empty otherwise.
        /// </summary>
        public IReadOnlyList<DynamicSqlGeneratedParameterInfo> Parameters { get; init; }
            = Array.Empty<DynamicSqlGeneratedParameterInfo>();

        /// <summary>
        /// Gets all diagnostics produced by the pipeline.
        /// </summary>
        public IReadOnlyList<DynamicSqlGenerationDiagnostic> Diagnostics { get; init; }
            = Array.Empty<DynamicSqlGenerationDiagnostic>();

        /// <summary>
        /// Gets source mappings when requested by
        /// <see cref="DynamicSqlGenerationOptions.IncludeSourceMappings"/>.
        /// </summary>
        public IReadOnlyList<DynamicSqlSourceMapping> SourceMappings { get; init; }
            = Array.Empty<DynamicSqlSourceMapping>();

        /// <summary>
        /// Gets a convenience view of blocking non-manual-review error
        /// diagnostic messages.
        /// </summary>
        public IReadOnlyList<string> Errors { get; init; } = Array.Empty<string>();

        /// <summary>
        /// Gets a convenience view of warning diagnostic messages.
        /// </summary>
        public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();

        /// <summary>
        /// Gets a convenience view of blocking manual-review diagnostic
        /// messages.
        /// </summary>
        public IReadOnlyList<string> ManualReviewItems { get; init; }
            = Array.Empty<string>();
    }
}
