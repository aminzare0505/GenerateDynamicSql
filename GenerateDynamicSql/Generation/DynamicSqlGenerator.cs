using GenerateDynamicSql.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Generation;

public sealed class DynamicSqlGenerator
{
    public DynamicSqlResult Generate(
        string sqlBody,
        IReadOnlyList<SqlParameterDefinition> parameters)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sqlBody);
        ArgumentNullException.ThrowIfNull(parameters);

        var parameterDefinitions = BuildParameterDefinitions(parameters);
        var parameterBindings = BuildParameterBindings(parameters);

        var sql = new StringBuilder();

        sql.AppendLine("DECLARE @SQL NVARCHAR(MAX);");
        sql.AppendLine();

        sql.AppendLine("SET @SQL = N'");
        sql.AppendLine(EscapeSqlString(sqlBody));
        sql.AppendLine("';");
        sql.AppendLine();

        sql.AppendLine("EXEC sys.sp_executesql");
        sql.AppendLine("    @SQL,");

        if (parameters.Count > 0)
        {
            sql.AppendLine($"    N'{EscapeSqlString(parameterDefinitions)}',");

            sql.AppendLine($"    {parameterBindings};");
        }
        else
        {
            sql.AppendLine("    NULL;");
        }

        return new DynamicSqlResult
        {
            Sql = sql.ToString(),
            ParameterDefinitions = parameterDefinitions,
            Parameters = parameters
        };
    }

    private static string BuildParameterDefinitions(
        IReadOnlyList<SqlParameterDefinition> parameters)
    {
        return string.Join(
            ", ",
            parameters.Select(p => $"{p.Name} {p.DataType}"));
    }

    private static string BuildParameterBindings(
        IReadOnlyList<SqlParameterDefinition> parameters)
    {
        return string.Join(
            ", ",
            parameters.Select(p => $"{p.Name} = {p.Name}"));
    }

    private static string EscapeSqlString(string value)
    {
        return value.Replace("'", "''");
    }
}