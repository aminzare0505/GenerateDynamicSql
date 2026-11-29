using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models.TemporaryTableAnalysis
{
    /// <summary>
    /// Defines the types of temporary table lifecycle issues.
    /// </summary>
    public enum SqlTemporaryTableLifecycleIssueType
    {
        ReferenceBeforeCreate,
        ReferenceAfterDrop,
        DuplicateCreate,
        DropBeforeCreate
    }

    /// <summary>
    /// Represents a lifecycle issue discovered for a temporary table.
    /// </summary>
    public sealed class SqlTemporaryTableLifecycleIssue
    {
        /// <summary>
        /// Gets the temporary table name.
        /// </summary>
        public required string TableName { get; init; }

        /// <summary>
        /// Gets the issue type.
        /// </summary>
        public required SqlTemporaryTableLifecycleIssueType IssueType { get; init; }

        /// <summary>
        /// Gets the SQL offset where the issue was detected.
        /// </summary>
        public int StartOffset { get; init; }

        /// <summary>
        /// Gets a description of the issue.
        /// </summary>
        public required string Message { get; init; }
    }
}
