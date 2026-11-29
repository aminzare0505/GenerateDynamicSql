using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models.TemporaryTableAnalysis
{

    /// <summary>
    /// Represents the usage information of a temporary table.
    /// </summary>
    public sealed class SqlTemporaryTableUsageInfo
    {
        /// <summary>
        /// Gets the name of the temporary table.
        /// </summary>
        public required string TableName { get; init; }

        /// <summary>
        /// Gets whether the table is created in the SQL script.
        /// </summary>
        public bool IsCreated { get; init; }

        /// <summary>
        /// Gets whether the table is read by any SQL operation.
        /// </summary>
        public bool IsRead { get; init; }

        /// <summary>
        /// Gets whether the table is written to by any SQL operation.
        /// </summary>
        public bool IsWritten { get; init; }

        /// <summary>
        /// Gets whether the table is dropped in the SQL script.
        /// </summary>
        public bool IsDropped { get; init; }

        /// <summary>
        /// Gets whether the table has no detected read operations.
        /// </summary>
        public bool HasNoReadOperations => IsCreated && !IsRead;
        /// <summary>
        /// Gets whether the table has been written to
        /// but has no detected read operations.
        /// </summary>
        public bool IsWrittenButNotRead => IsWritten && !IsRead;
        /// <summary>
        /// Gets the number of detected read references.
        /// </summary>
        public int ReadReferenceCount { get; init; }

        /// <summary>
        /// Gets the number of detected write references.
        /// </summary>
        public int WriteReferenceCount { get; init; }
    }

}
