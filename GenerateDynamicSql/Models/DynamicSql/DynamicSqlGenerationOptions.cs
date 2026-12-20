namespace GenerateDynamicSql.Models.DynamicSql
{
    /// <summary>
    /// Options controlling preservation-only Dynamic SQL generation. Options
    /// may narrow generation but never bypass validation, eligibility, or
    /// safety gates.
    /// </summary>
    public sealed class DynamicSqlGenerationOptions
    {
        /// <summary>
        /// Gets the requested generation mode. Only
        /// <see cref="DynamicSqlGenerationMode.PreserveSemantics"/> is
        /// supported in this release.
        /// </summary>
        public DynamicSqlGenerationMode Mode { get; init; }
            = DynamicSqlGenerationMode.PreserveSemantics;

        /// <summary>
        /// Gets whether large dynamic SQL literals are split into adjacent
        /// national string constants joined by the <c>+</c> operator. Only
        /// generator-emitted constant SQL text is concatenated; runtime values
        /// are never concatenated.
        /// </summary>
        public bool ChunkLargeSqlLiterals { get; init; } = true;

        /// <summary>
        /// Gets whether source mappings are included in the result.
        /// </summary>
        public bool IncludeSourceMappings { get; init; } = true;

        /// <summary>
        /// Gets the reserved prefix used for generator-emitted variable names.
        /// The prefix must start with <c>@</c> followed by an identifier
        /// fragment. Collisions with source names are resolved by
        /// deterministic suffixing.
        /// </summary>
        public string GeneratedVariablePrefix { get; init; } = "@__GDS_";

        /// <summary>
        /// Gets the caller/deployment acknowledgement that callers have the
        /// permissions required by the dynamic SQL batch. Ownership chaining
        /// does not apply to dynamic SQL, so this acknowledgement is required
        /// when the body references schema objects or executes procedures.
        /// </summary>
        public bool CallerPermissionsVerified { get; init; }

        /// <summary>
        /// Gets optional predicate identifiers selected for parameter-dependent
        /// generation (future Mode B). Mode B is not implemented in this
        /// release; a non-empty list is rejected.
        /// </summary>
        public IReadOnlyList<int> SelectedOptionalPredicateIds { get; init; }
            = Array.Empty<int>();
    }
}
