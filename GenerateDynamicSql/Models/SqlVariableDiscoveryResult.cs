using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models;

public sealed class SqlVariableDiscoveryResult
{
    public IReadOnlyList<SqlLocalVariable> LocalVariables { get; init; }
        = Array.Empty<SqlLocalVariable>();

    public IReadOnlyList<string> ReferencedVariables { get; init; }
        = Array.Empty<string>();

    public IReadOnlyList<string> UnresolvedVariables { get; init; }
        = Array.Empty<string>();
}