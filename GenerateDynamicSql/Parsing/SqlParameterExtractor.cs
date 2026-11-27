 
using GenerateDynamicSql.Models;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace GenerateDynamicSql.Parsing;

public sealed class SqlParameterExtractor
{
    public IReadOnlyList<SqlParameterDefinition> Extract(
        TSqlFragment fragment)
    {
        ArgumentNullException.ThrowIfNull(fragment);

        if (fragment is not TSqlScript script)
            throw new ArgumentException(
                "Expected a TSqlScript fragment.",
                nameof(fragment));

        var procedures = script.Batches
            .SelectMany(batch => batch.Statements)
            .OfType<ProcedureStatementBody>()
            .ToList();

        if (procedures.Count == 0)
            return Array.Empty<SqlParameterDefinition>();

        if (procedures.Count != 1)
            throw new NotSupportedException(
                "Only one stored procedure per input script is supported.");

        var procedure = procedures[0];

        return procedure.Parameters
            .Select(parameter => new SqlParameterDefinition
            {
                Name = parameter.VariableName.Value,
                DataType = GenerateDataType(parameter.DataType),
                DefaultValue = parameter.Value?.ScriptTokenStream is not null
                    ? GetFragmentText(parameter.Value)
                    : null,
                IsOutput = parameter.Modifier == ParameterModifier.Output
            })
            .ToList();
    }

    private static string GenerateDataType(DataTypeReference dataType)
    {
        var generator = new Sql160ScriptGenerator();
        generator.GenerateScript(dataType, out var result);

        return result;
    }

    private static string GetFragmentText(TSqlFragment fragment)
    {
        var generator = new Sql160ScriptGenerator();
        generator.GenerateScript(fragment, out var result);

        return result;
    }
}