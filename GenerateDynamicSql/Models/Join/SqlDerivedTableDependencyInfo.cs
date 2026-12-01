using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models.Join
{

    /// <summary>
    /// Contains dependency information for a derived table.
    /// </summary>
    public sealed class SqlDerivedTableDependencyInfo
    {
        /// <summary>
        /// Gets the derived table alias.
        /// </summary>
        public required string Alias { get; init; }

        /// <summary>
        /// Indicates whether the derived table references an outer query alias.
        /// </summary>
        public bool IsCorrelated { get; init; }

        /// <summary>
        /// Gets the aliases from the outer query referenced by the derived table.
        /// </summary>
        public IReadOnlyList<string> ReferencedOuterAliases { get; init; }
            = Array.Empty<string>();
    }

}
