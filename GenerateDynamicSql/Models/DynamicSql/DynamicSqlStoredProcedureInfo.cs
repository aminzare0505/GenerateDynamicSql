using GenerateDynamicSql.Models.Results.DynamicSql;

namespace GenerateDynamicSql.Models.DynamicSql
{
    /// <summary>
    /// Contains the stored procedure identity, source body span, and
    /// creation-time metadata required by preservation-only Dynamic SQL
    /// generation.
    /// </summary>
    public sealed class DynamicSqlStoredProcedureInfo
    {
        /// <summary>
        /// Gets the stored procedure base name (without schema) as written in
        /// the procedure header.
        /// </summary>
        public required string ProcedureName { get; init; }

        /// <summary>
        /// Gets the stored procedure schema name when known. When supplied it
        /// must match the parsed procedure header.
        /// </summary>
        public string? SchemaName { get; init; }

        /// <summary>
        /// Gets the start offset of the complete procedure body statement
        /// list in <see cref="DynamicSqlGenerationRequest.OriginalScript"/>.
        /// </summary>
        public required int BodyStartOffset { get; init; }

        /// <summary>
        /// Gets the length of the complete procedure body statement list in
        /// <see cref="DynamicSqlGenerationRequest.OriginalScript"/>.
        /// </summary>
        public required int BodyLength { get; init; }

        /// <summary>
        /// Gets the optional expected SHA-256 hash (hex) of
        /// <see cref="DynamicSqlGenerationRequest.OriginalScript"/>.
        /// </summary>
        public string? ExpectedSourceHash { get; init; }

        /// <summary>
        /// Gets the creation-time <c>ANSI_NULLS</c> module setting supplied
        /// from catalog metadata. <see langword="null"/> means unknown and
        /// causes <see cref="DynamicSqlGenerationStatus.RequiresManualReview"/>.
        /// </summary>
        public bool? AnsiNullsOn { get; init; }

        /// <summary>
        /// Gets the creation-time <c>QUOTED_IDENTIFIER</c> module setting
        /// supplied from catalog metadata. <see langword="null"/> means
        /// unknown and causes
        /// <see cref="DynamicSqlGenerationStatus.RequiresManualReview"/>.
        /// </summary>
        public bool? QuotedIdentifierOn { get; init; }
    }
}
