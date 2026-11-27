using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models;

public sealed class DynamicSqlResult
{
    public required string Sql { get; init; }

    public required string ParameterDefinitions { get; init; }

    public IReadOnlyList<SqlParameterDefinition> Parameters { get; init; }
        = Array.Empty<SqlParameterDefinition>();
}