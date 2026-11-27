using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models;

public sealed class SqlParameterResolutionResult
{
    public IReadOnlyList<SqlParameterDefinition> Parameters { get; init; }
        = Array.Empty<SqlParameterDefinition>();

    public IReadOnlyList<string> Errors { get; init; }
        = Array.Empty<string>();

    public bool IsValid => Errors.Count == 0;
}