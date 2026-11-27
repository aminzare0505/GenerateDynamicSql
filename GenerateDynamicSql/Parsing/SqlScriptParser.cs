 
using GenerateDynamicSql.Models;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Parsing;

public sealed class SqlScriptParser
{
    public SqlParseResult Parse(SqlInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (string.IsNullOrWhiteSpace(input.Script))
            throw new ArgumentException(
                "SQL script cannot be empty.",
                nameof(input));

        var parser = new TSql160Parser(
            initialQuotedIdentifiers: true);

        using var reader = new StringReader(input.Script);

        var fragment = parser.Parse(reader, out var errors);

        if (errors.Count > 0)
        {
            return new SqlParseResult
            {
                InputType = input.InputType,
                OriginalScript = input.Script,
                SqlBody = string.Empty,
                IsValid = false,
                Errors = errors
                    .Select(e => $"Line {e.Line}, Column {e.Column}: {e.Message}")
                    .ToArray()
            };
        }

        var detectedType = DetectInputType(fragment);

        if (input.InputType != SqlInputType.Auto &&
            input.InputType != detectedType)
        {
            return new SqlParseResult
            {
                InputType = detectedType,
                OriginalScript = input.Script,
                SqlBody = string.Empty,
                IsValid = false,
                Errors = new[]
                {
                    $"Expected {input.InputType}, but detected {detectedType}."
                }
            };
        }


        //var bodyExtractor = new SqlBodyExtractor();

        //var sqlBody = bodyExtractor.ExtractWithRange(
        //    fragment,
        //    input.Script);

        var bodyExtractor = new SqlBodyExtractor();

        string sqlBody;
        int sqlBodyStartOffset = 0;
        int sqlBodyLength = 0;

        if (detectedType == SqlInputType.StoredProcedure)
        {
            var extraction = bodyExtractor.ExtractWithRange(
                fragment,
                input.Script);

            sqlBody = extraction.SqlBody;
            sqlBodyStartOffset = extraction.StartOffset;
            sqlBodyLength = extraction.Length;
        }
        else
        {
            sqlBody = bodyExtractor.Extract(
                fragment,
                input.Script);
        }


        var parameterExtractor = new SqlParameterExtractor();

        var parameters = parameterExtractor.Extract(fragment);


        var variableDiscovery = new SqlVariableDiscovery();
        var variableResult = variableDiscovery.Discover(fragment);

        var additionalParser = new AdditionalParameterParser();

        var additionalParameters = additionalParser.Parse(
            input.AdditionalParameterDefinitions ?? string.Empty);

        var resolver = new SqlParameterResolver();
        var resolutionResult = resolver.Resolve(
            variableResult,
            parameters,
            additionalParameters);

        return new SqlParseResult
        {
            InputType = detectedType,
            OriginalScript = input.Script, 
            Parameters = parameters,
            AdditionalParameters = additionalParameters,
            VariableDiscovery = variableResult,
            ParameterResolution = resolutionResult,

            SqlBody = sqlBody,
            SqlBodyStartOffset = sqlBodyStartOffset,
            SqlBodyLength = sqlBodyLength,
            IsValid = true
        };
    }

    private static SqlInputType DetectInputType(TSqlFragment fragment)
    {
        if (fragment is TSqlScript script)
        {
            var hasProcedure = script.Batches
                .SelectMany(batch => batch.Statements)
                .Any(statement =>
                    statement is CreateProcedureStatement ||
                    statement is AlterProcedureStatement
            || statement is CreateOrAlterProcedureStatement);

            return hasProcedure
                ? SqlInputType.StoredProcedure
                : SqlInputType.Query;
        }

        return SqlInputType.Query;
    }
}
