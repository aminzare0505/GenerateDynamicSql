using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models.Join
{
    /// <summary>
    /// Defines the supported SQL JOIN types.
    /// </summary>
    public enum SqlJoinType
    {
        Unknown,
        Inner,
        Left,
        Right,
        Full,
        Cross,
        CrossApply,
        OuterApply
    }
}
