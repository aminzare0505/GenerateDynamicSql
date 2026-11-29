using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models.TemporaryTableAnalysis
{
    /// <summary>
    /// Defines the type of dependency between temporary tables.
    /// </summary>
    public enum SqlTemporaryTableDependencyType
    {
        /// <summary>
        /// The dependency type could not be determined.
        /// </summary>
        Unknown,

        /// <summary>
        /// The dependency was created through SELECT INTO.
        /// </summary>
        SelectInto,

        /// <summary>
        /// The dependency was created through INSERT SELECT.
        /// </summary>
        InsertSelect,

        /// <summary>
        /// The dependency was created through UPDATE FROM or JOIN.
        /// </summary>
        Update,

        /// <summary>
        /// The dependency was created through DELETE FROM or JOIN.
        /// </summary>
        Delete,

        /// <summary>
        /// The dependency was created through MERGE USING.
        /// </summary>
        Merge
    }
}
