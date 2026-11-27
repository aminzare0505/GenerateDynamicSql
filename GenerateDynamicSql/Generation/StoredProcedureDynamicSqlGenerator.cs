using GenerateDynamicSql.Models;
using GenerateDynamicSql.Parsing;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Generation
{

    using System.Text;

    public sealed class StoredProcedureDynamicSqlGenerator
    {
        public string Generate(SqlParseResult parseResult)
        {
            ArgumentNullException.ThrowIfNull(parseResult);

            if (!parseResult.IsValid)
                throw new InvalidOperationException("SQL is not valid.");

            if (parseResult.InputType != SqlInputType.StoredProcedure)
                throw new InvalidOperationException(
                    "Input must be a stored procedure.");

            if (parseResult.ParameterResolution is { IsValid: false } resolution)
            {
                throw new InvalidOperationException(
                    string.Join("; ", resolution.Errors));
            }

            var parameters = parseResult.Parameters;

            var originalScript = parseResult.OriginalScript;
            var bodyStart = parseResult.SqlBodyStartOffset;
            var bodyLength = parseResult.SqlBodyLength;

            if (bodyStart < 0 || bodyLength <= 0 ||
                bodyStart > originalScript.Length ||
                bodyLength > originalScript.Length - bodyStart)
            {
                throw new InvalidOperationException(
                    "Invalid SQL body range.");
            }

            var header = originalScript[..bodyStart];
            var suffix = originalScript[(bodyStart + bodyLength)..];

            var returnDetector = new SqlReturnStatementDetector();

            var hasReturn = returnDetector.ContainsReturn(
                parseResult.SqlBody);

            var returnVariable = hasReturn
                ? GenerateUniqueVariableName(parseResult)
                : null;

            var sqlBody = hasReturn
                ? new SqlReturnStatementRewriter().Rewrite(
                    parseResult.SqlBody,
                    returnVariable!)
                : parseResult.SqlBody;

            var parameterDefinitions = BuildParameterDefinitions(parameters);
            var parameterBindings = BuildParameterBindings(parameters);

            if (hasReturn)
            {
                parameterDefinitions = AppendParameter(
                    parameterDefinitions,
                    $"{returnVariable} INT OUTPUT");

                parameterBindings = AppendParameter(
                    parameterBindings,
                    $"{returnVariable} = {returnVariable} OUTPUT");
            }

            var sql = new StringBuilder();

            if (hasReturn)
            {
                sql.AppendLine(
                    $"DECLARE {returnVariable} INT = 0;");
            }

            sql.AppendLine("DECLARE @SQL NVARCHAR(MAX);");
            sql.AppendLine();

            sql.AppendLine("SET @SQL = N'");
            sql.AppendLine(EscapeSqlString(sqlBody));
            sql.AppendLine("';");
            sql.AppendLine();

            sql.AppendLine("EXEC sys.sp_executesql");
            sql.AppendLine("    @SQL");

            if (!string.IsNullOrEmpty(parameterDefinitions))
            {
                sql.AppendLine(
                    "    , N'" +
                    EscapeSqlString(parameterDefinitions) + "'");

                sql.AppendLine(
                    "    , " + parameterBindings + ";");
            }
            else
            {
                sql.AppendLine(";");
            }

            if (hasReturn)
            {
                sql.AppendLine();
                sql.AppendLine($"RETURN {returnVariable};");
            }

            return header + sql + suffix;
        }

        private static string BuildParameterDefinitions(
            IReadOnlyList<SqlParameterDefinition> parameters)
        {
            return string.Join(
                ", ",
                parameters.Select(p =>
                    $"{p.Name} {p.DataType}" +
                    (p.IsOutput ? " OUTPUT" : "")));
        }

        private static string BuildParameterBindings(
            IReadOnlyList<SqlParameterDefinition> parameters)
        {
            return string.Join(
                ", ",
                parameters.Select(p =>
                    $"{p.Name} = {p.Name}" +
                    (p.IsOutput ? " OUTPUT" : "")));
        }

        private static string AppendParameter(
            string existing,
            string parameter)
        {
            return string.IsNullOrEmpty(existing)
                ? parameter
                : existing + ", " + parameter;
        }

        private static string GenerateUniqueVariableName(
            SqlParseResult parseResult)
        {
            var usedNames = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);

            foreach (var parameter in parseResult.Parameters)
                usedNames.Add(parameter.Name);

            foreach (var parameter in parseResult.AdditionalParameters)
                usedNames.Add(parameter.Name);

            foreach (var variable in parseResult.VariableDiscovery.LocalVariables)
                usedNames.Add(variable.Name);

            foreach (var variable in parseResult.VariableDiscovery.ReferencedVariables)
                usedNames.Add(variable);

            const string baseName = "@__GeneratedReturnValue";

            var candidate = baseName;
            var index = 1;

            while (usedNames.Contains(candidate))
            {
                candidate = $"{baseName}{index}";
                index++;
            }

            return candidate;
        }

        private static string EscapeSqlString(string value)
        {
            return value.Replace("'", "''");
        }
    }

    public sealed class StoredProcedureDynamicSqlGeneratorOld
    {
        public string Generate(SqlParseResult parseResult)
        {
            ArgumentNullException.ThrowIfNull(parseResult);

            if (!parseResult.IsValid)
                throw new InvalidOperationException("SQL is not valid.");
            var returnDetector = new SqlReturnStatementDetector();

            if (returnDetector.ContainsReturn(parseResult.SqlBody))
            {
                throw new NotSupportedException(
                    "Stored procedures containing RETURN statements " +
                    "are not supported yet.");
            }
            // var parameters = parseResult.ParameterResolution.Parameters;
            var parameters = parseResult.Parameters;
            var originalScript = parseResult.OriginalScript;
            var bodyStart = parseResult.SqlBodyStartOffset;
            var bodyLength = parseResult.SqlBodyLength;

            var header = originalScript[..bodyStart];

            var suffix = originalScript[(bodyStart + bodyLength)..];

            var parameterDefinitions = BuildParameterDefinitions(parameters);
            var parameterBindings = BuildParameterBindings(parameters);
            if (!parseResult.ParameterResolution.IsValid)
            {
                throw new InvalidOperationException(
                    string.Join("; ", parseResult.ParameterResolution.Errors));
            }
            var sql = new StringBuilder();

            sql.AppendLine();
            sql.AppendLine("DECLARE @_GeneratedDynamicSql NVARCHAR(MAX);");
            sql.AppendLine();

            sql.AppendLine("SET @_GeneratedDynamicSql = N'");
            sql.AppendLine(EscapeSqlString(parseResult.SqlBody));
            sql.AppendLine("';");
            sql.AppendLine();

            sql.AppendLine("EXEC sys.sp_executesql");
            sql.AppendLine("    @_GeneratedDynamicSql");

            if (parameters.Count > 0)
            {
                sql.AppendLine("    , N'" + EscapeSqlString(parameterDefinitions) + "'");
                sql.AppendLine("    , " + parameterBindings + ";");
            }
            else
            {
                sql.AppendLine(";");
            }

            return header + sql + suffix;
        }

        private static string BuildParameterDefinitions(
            IReadOnlyList<SqlParameterDefinition> parameters)
        {
            return string.Join(
                ", ",
                parameters.Select(p =>
                    $"{p.Name} {p.DataType}" +
                    (p.IsOutput ? " OUTPUT" : "")));
        }

        private static string BuildParameterBindings(
            IReadOnlyList<SqlParameterDefinition> parameters)
        {
            return string.Join(
                ", ",
                parameters.Select(p =>
                    $"{p.Name} = {p.Name}" +
                    (p.IsOutput ? " OUTPUT" : "")));
        }

        private static string EscapeSqlString(string value)
        {
            return value.Replace("'", "''");
        }
    }
}
