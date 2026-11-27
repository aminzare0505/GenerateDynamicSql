using GenerateDynamicSql.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models;
public sealed class SqlParseResult
{
    public required SqlInputType InputType { get; init; }

    public required string OriginalScript { get; init; }

    public required string SqlBody { get; init; }

    public bool IsValid { get; init; }

    public IReadOnlyList<string> Errors { get; init; }
        = Array.Empty<string>();
    public IReadOnlyList<SqlParameterDefinition> Parameters { get; init; }
    = Array.Empty<SqlParameterDefinition>();
    public SqlVariableDiscoveryResult? VariableDiscovery { get; init; }
    public IReadOnlyList<SqlParameterDefinition> AdditionalParameters { get; init; }
    = Array.Empty<SqlParameterDefinition>();
    public SqlParameterResolutionResult? ParameterResolution { get; init; }
 
    public int SqlBodyStartOffset { get; init; }

    public int SqlBodyLength { get; init; }
}