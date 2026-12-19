namespace GenerateDynamicSql.Models.Join
{
    /// <summary>
    /// Identifies how a table source is declared inside a query scope or JOIN.
    /// </summary>
    public enum SqlTableSourceKind
    {
        /// <summary>
        /// The table source kind could not be determined.
        /// </summary>
        Unknown,

        /// <summary>
        /// A named base table.
        /// </summary>
        NamedTable,

        /// <summary>
        /// A query derived table.
        /// </summary>
        DerivedTable,

        /// <summary>
        /// A table-valued function or built-in rowset function.
        /// </summary>
        TableValuedFunction,

        /// <summary>
        /// A table variable.
        /// </summary>
        TableVariable,

        /// <summary>
        /// An OPENJSON table source.
        /// </summary>
        OpenJson,

        /// <summary>
        /// A PIVOT table source.
        /// </summary>
        Pivot,

        /// <summary>
        /// An UNPIVOT table source.
        /// </summary>
        Unpivot,

        /// <summary>
        /// Another recognized table source kind.
        /// </summary>
        Other
    }
}
