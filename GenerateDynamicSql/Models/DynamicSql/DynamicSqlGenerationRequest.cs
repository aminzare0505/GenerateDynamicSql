using GenerateDynamicSql.Models.Results.Join;

namespace GenerateDynamicSql.Models.DynamicSql
{
    /// <summary>
    /// Immutable input for preservation-only Dynamic SQL generation. The
    /// analysis model is treated as a read-only snapshot and is never mutated.
    /// </summary>
    public sealed class DynamicSqlGenerationRequest
    {
        /// <summary>
        /// Gets the complete original stored procedure script text.
        /// </summary>
        public required string OriginalScript { get; init; }

        /// <summary>
        /// Gets the existing Analysis Model snapshot for
        /// <see cref="OriginalScript"/>.
        /// </summary>
        public required SqlJoinUsageAnalysisResult Analysis { get; init; }

        /// <summary>
        /// Gets the stored procedure metadata and body span.
        /// </summary>
        public required DynamicSqlStoredProcedureInfo Procedure { get; init; }

        /// <summary>
        /// Gets the generation options.
        /// </summary>
        public required DynamicSqlGenerationOptions Options { get; init; }
    }
}
