namespace GenerateDynamicSql.Models.DynamicSql
{
    /// <summary>
    /// Maps an original source region to a region in the generated script.
    /// </summary>
    public sealed class DynamicSqlSourceMapping
    {
        /// <summary>
        /// Gets the mapping kind.
        /// </summary>
        public required DynamicSqlSourceMappingKind Kind { get; init; }

        /// <summary>
        /// Gets the original source start offset, or <see langword="null"/>
        /// for generated-only regions.
        /// </summary>
        public int? OriginalStartOffset { get; init; }

        /// <summary>
        /// Gets the original source length, or <see langword="null"/> for
        /// generated-only regions.
        /// </summary>
        public int? OriginalLength { get; init; }

        /// <summary>
        /// Gets the generated script start offset.
        /// </summary>
        public required int GeneratedStartOffset { get; init; }

        /// <summary>
        /// Gets the generated script length.
        /// </summary>
        public required int GeneratedLength { get; init; }
    }
}
