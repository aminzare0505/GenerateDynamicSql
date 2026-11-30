using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models.TemporaryTableAnalysis
{

    /// <summary>
    /// Represents the complete analysis information of a temporary table.
    /// </summary>
    public sealed class SqlTemporaryTableReportEntry
    {
        /// <summary>
        /// Gets the temporary table name.
        /// </summary>
        public required string TableName { get; init; }

        /// <summary>
        /// Gets whether the table is created.
        /// </summary>
        public bool IsCreated { get; init; }

        /// <summary>
        /// Gets whether the table is read.
        /// </summary>
        public bool IsRead { get; init; }

        /// <summary>
        /// Gets whether the table is written to.
        /// </summary>
        public bool IsWritten { get; init; }

        /// <summary>
        /// Gets whether the table is dropped.
        /// </summary>
        public bool IsDropped { get; init; }

        /// <summary>
        /// Gets the total number of detected references.
        /// </summary>
        public int ReferenceCount { get; init; }

        /// <summary>
        /// Gets the number of detected read references.
        /// </summary>
        public int ReadReferenceCount { get; init; }

        /// <summary>
        /// Gets the number of detected write references.
        /// </summary>
        public int WriteReferenceCount { get; init; }

        /// <summary>
        /// Gets the temporary tables this table depends on.
        /// </summary>
        public IReadOnlyList<string> DependsOn { get; init; }
            = Array.Empty<string>();

        /// <summary>
        /// Gets the temporary tables that depend on this table.
        /// </summary>
        public IReadOnlyList<string> Dependents { get; init; }
            = Array.Empty<string>();

        /// <summary>
        /// Gets lifecycle issues associated with this table.
        /// </summary>
        public IReadOnlyList<SqlTemporaryTableLifecycleIssue> LifecycleIssues
        { get; init; } = Array.Empty<SqlTemporaryTableLifecycleIssue>();

        /// <summary>
        /// Gets whether this table has lifecycle issues.
        /// </summary>
        public bool HasLifecycleIssues => LifecycleIssues.Count > 0;

        /// <summary>
        /// Gets whether the table has no detected read operations.
        /// </summary>
        public bool HasNoReadOperations => IsCreated && !IsRead;

        /// <summary>
        /// Gets whether the table is written to but never read.
        /// </summary>
        public bool IsWrittenButNotRead => IsWritten && !IsRead;
        /// <summary>
        /// Gets whether the temporary table is potentially unused.
        /// </summary>
        public bool IsPotentiallyUnused => IsCreated && !IsRead;

        /// <summary>
        /// Gets whether other temporary tables depend on this table.
        /// </summary>
        public bool HasDependents => Dependents.Count > 0;
    }

}
