namespace GenerateDynamicSql.Models.Join
{
    /// <summary>
    /// Identifies the type of query scope represented by a
    /// <see cref="SqlQueryScopeInfo"/>.
    /// </summary>
    public enum SqlQueryScopeKind
    {
        /// <summary>
        /// The query scope kind could not be determined.
        /// </summary>
        Unknown,

        /// <summary>
        /// A SELECT query specification scope.
        /// </summary>
        Select,

        /// <summary>
        /// An INSERT statement scope.
        /// </summary>
        Insert,

        /// <summary>
        /// An UPDATE statement scope.
        /// </summary>
        Update,

        /// <summary>
        /// A DELETE statement scope.
        /// </summary>
        Delete,

        /// <summary>
        /// A MERGE statement scope.
        /// </summary>
        Merge
    }
}
