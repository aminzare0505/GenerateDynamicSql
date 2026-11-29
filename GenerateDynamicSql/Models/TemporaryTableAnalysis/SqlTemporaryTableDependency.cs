using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models.TemporaryTableAnalysis
{
    /// <summary>
    /// Represents a dependency between two temporary tables.
    /// </summary>
    public sealed class SqlTemporaryTableDependency
    {
        /// <summary>
        /// Gets the name of the temporary table that depends on another table.
        /// </summary>
        public required string DependentTable { get; init; }

        /// <summary>
        /// Gets the name of the temporary table used as a dependency.
        /// </summary>
        public required string SourceTable { get; init; }

        /// <summary>
        /// Gets the type of dependency.
        /// </summary>
        public SqlTemporaryTableDependencyType DependencyType { get; init; }
            = SqlTemporaryTableDependencyType.Unknown;

        /// <summary>
        /// Gets the source offset of the SQL statement that creates the dependency.
        /// </summary>
        public int StartOffset { get; init; }
    }
}
