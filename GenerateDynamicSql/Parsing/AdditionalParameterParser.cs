 
using GenerateDynamicSql.Models;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace GenerateDynamicSql.Parsing;

public sealed class AdditionalParameterParser
{
    public IReadOnlyList<SqlParameterDefinition> Parse(string definitions)
    {
        if (string.IsNullOrWhiteSpace(definitions))
            return Array.Empty<SqlParameterDefinition>();

        var sql = $"CREATE PROCEDURE dbo.__TemporaryProcedure {definitions} AS BEGIN SELECT 1 END";

        var parser = new TSql160Parser(initialQuotedIdentifiers: true);

        using var reader = new StringReader(sql);

        var fragment = parser.Parse(reader, out var errors);

        if (errors.Count > 0)
        {
            var messages = string.Join(
                Environment.NewLine,
                errors.Select(e => $"Line {e.Line}, Column {e.Column}: {e.Message}"));

            throw new ArgumentException(
                $"Invalid parameter definitions:{Environment.NewLine}{messages}",
                nameof(definitions));
        }

        if (fragment is not TSqlScript script)
            throw new InvalidOperationException("Unexpected ScriptDom result.");

        var procedure = script.Batches
            .SelectMany(batch => batch.Statements)
            .OfType<ProcedureStatementBody>()
            .SingleOrDefault();

        if (procedure is null)
            throw new InvalidOperationException(
                "Could not parse parameter definitions.");

        var generator = new Sql160ScriptGenerator();

        return procedure.Parameters
            .Select(parameter =>
            {
                generator.GenerateScript(parameter.DataType, out var dataType);

                string? defaultValue = null;

                if (parameter.Value is not null)
                    generator.GenerateScript(parameter.Value, out defaultValue);

                return new SqlParameterDefinition
                {
                    Name = parameter.VariableName.Value,
                    DataType = dataType,
                    DefaultValue = defaultValue,
                    IsOutput = parameter.Modifier == ParameterModifier.Output
                };
            })
            .ToList();
    }
}