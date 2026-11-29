using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models.TemporaryTableAnalysis
{
    /// <summary>
    /// Represents the role of a temporary table within a SQL statement.
    /// </summary>
    public enum SqlTemporaryTableReferenceRole
    {
        /// <summary>
        /// The role could not be determined.
        /// </summary>
        Unknown,

        /// <summary>
        /// The table is the target of a data modification statement.
        /// </summary>
        Target,

        /// <summary>
        /// The table provides data to a data modification statement.
        /// </summary>
        Source,

        /// <summary>
        /// The table is read by a query.
        /// </summary>
        Read
    }
}
