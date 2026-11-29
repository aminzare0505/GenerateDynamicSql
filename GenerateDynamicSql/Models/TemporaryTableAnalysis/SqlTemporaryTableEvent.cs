using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models.TemporaryTableAnalysis
{
    /// <summary>
    /// Defines the types of temporary table lifecycle events.
    /// </summary>
    public enum SqlTemporaryTableEventType
    {
        Create,
        SelectInto,
        Reference,
        Drop
    }
    /// <summary>
    /// Defines the types of operations performed on temporary tables.
    /// </summary>
    public enum SqlTemporaryTableOperationType
    {
        Unknown,
        Select,
        Insert,
        Update,
        Delete,
        Merge
    }

    /// <summary>
    /// Represents a lifecycle event associated with a temporary table.
    /// </summary>
    public sealed class SqlTemporaryTableEvent
    {
        /// <summary>
        /// Gets the temporary table name.
        /// </summary>
        public required string TableName { get; init; }

        /// <summary>
        /// Gets the event type.
        /// </summary>
        public required SqlTemporaryTableEventType EventType { get; init; }

        /// <summary>
        /// Gets the starting offset of the event in the original SQL script.
        /// </summary>
        public int StartOffset { get; init; }

        /// <summary>
        /// Gets the length of the SQL fragment associated with the event.
        /// </summary>
        public int FragmentLength { get; init; }
        /// <summary>
        /// Gets a value indicating whether the DROP statement uses IF EXISTS.
        /// </summary>
        public bool IsIfExists { get; init; }
        /// <summary>
        /// Gets the SQL operation associated with this event.
        /// </summary>
        public SqlTemporaryTableOperationType OperationType { get; init; }
            = SqlTemporaryTableOperationType.Unknown;
        /// <summary>
        /// Gets the role of the temporary table in the SQL statement.
        /// </summary>
        public SqlTemporaryTableReferenceRole Role { get; init; }
            = SqlTemporaryTableReferenceRole.Unknown;
    }
}
