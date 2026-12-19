using System;
using System.Collections.Generic;

namespace GenerateDynamicSql.Models.Join
{
    /// <summary>
    /// Describes a table source declared inside a query scope.
    /// </summary>
    public sealed class SqlScopeTableInfo
    {
        /// <summary>
        /// Gets the table name. For derived tables and table-valued functions
        /// this is the derived alias or source name when available.
        /// </summary>
        public required string TableName { get; init; }

        /// <summary>
        /// Gets the identifiers of the table source as written when available.
        /// For named tables and schema-object table-valued functions this
        /// preserves the written identifiers; for table variables it contains
        /// the variable name; for derived tables it contains the alias when
        /// available. Other recognized source kinds may expose an empty list.
        /// </summary>
        public IReadOnlyList<string> TableIdentifiers { get; init; }
            = Array.Empty<string>();

        /// <summary>
        /// Gets the exposed alias, if one is present.
        /// </summary>
        public string? Alias { get; init; }

        /// <summary>
        /// Gets whether the source is a derived table.
        /// </summary>
        public bool IsDerivedTable { get; init; }

        /// <summary>
        /// Gets the source kind.
        /// </summary>
        public SqlTableSourceKind SourceKind { get; init; }
            = SqlTableSourceKind.Unknown;
    }
}
