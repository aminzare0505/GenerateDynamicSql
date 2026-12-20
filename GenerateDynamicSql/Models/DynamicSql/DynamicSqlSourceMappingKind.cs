namespace GenerateDynamicSql.Models.DynamicSql
{
    /// <summary>
    /// Identifies the kind of region mapped between the original script and
    /// the generated script.
    /// </summary>
    public enum DynamicSqlSourceMappingKind
    {
        /// <summary>
        /// Original procedure header preserved byte-for-byte.
        /// </summary>
        PreservedHeader,

        /// <summary>
        /// Original procedure body preserved verbatim as transport-encoded
        /// dynamic SQL text.
        /// </summary>
        PreservedBodyEmbedded,

        /// <summary>
        /// Original suffix preserved byte-for-byte.
        /// </summary>
        PreservedSuffix,

        /// <summary>
        /// Generated Dynamic SQL wrapper text that has no original source
        /// span.
        /// </summary>
        GeneratedWrapper
    }
}
