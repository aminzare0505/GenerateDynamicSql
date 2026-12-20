namespace GenerateDynamicSql.Models.DynamicSql
{
    /// <summary>
    /// Identifies the SQL generation mode requested for Dynamic SQL
    /// generation. Only preservation-only Mode A
    /// (<see cref="PreserveSemantics"/>) is implemented in this release.
    /// </summary>
    public enum DynamicSqlGenerationMode
    {
        /// <summary>
        /// Preserve-Semantics Mode A: emit a whole-body
        /// <c>sys.sp_executesql</c> wrapper without modifying the original
        /// procedure body or SQL logic.
        /// </summary>
        PreserveSemantics = 0
    }
}
