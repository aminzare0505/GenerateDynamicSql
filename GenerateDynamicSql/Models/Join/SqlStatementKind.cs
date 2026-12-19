namespace GenerateDynamicSql.Models.Join
{
    /// <summary>
    /// Identifies the SQL statement context that contains a JOIN or data
    /// modification.
    /// </summary>
    public enum SqlStatementKind
    {
        /// <summary>
        /// The statement kind could not be determined.
        /// </summary>
        Unknown,

        /// <summary>
        /// A SELECT statement or query specification.
        /// </summary>
        Select,

        /// <summary>
        /// An INSERT statement.
        /// </summary>
        Insert,

        /// <summary>
        /// An UPDATE statement.
        /// </summary>
        Update,

        /// <summary>
        /// A DELETE statement.
        /// </summary>
        Delete,

        /// <summary>
        /// A MERGE statement.
        /// </summary>
        Merge
    }
}
