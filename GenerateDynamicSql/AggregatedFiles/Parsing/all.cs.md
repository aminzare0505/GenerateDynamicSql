# Combined Files: `.cs`

Each section identifies the original file, followed by its content in a separate code block.

## File: `Parsing/AdditionalParameterParser.cs`

### Description
Original file content is shown in the code block below.

### Content

```cs
 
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
```

## File: `Parsing/SqlBodyExtractor.cs`

### Description
Original file content is shown in the code block below.

### Content

```cs
using GenerateDynamicSql.Models;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using System.Linq;

namespace GenerateDynamicSql.Parsing
{
    public sealed class SqlBodyExtractor
    {
        public string Extract(TSqlFragment fragment, string originalScript)
        {
            ArgumentNullException.ThrowIfNull(fragment);
            ArgumentException.ThrowIfNullOrWhiteSpace(originalScript);

            if (fragment is not TSqlScript script)
                throw new ArgumentException(
                    "Expected a TSqlScript fragment.",
                    nameof(fragment));

            var procedures = script.Batches
                .SelectMany(batch => batch.Statements)
                .OfType<ProcedureStatementBody>()
                .ToList();

            if (procedures.Count == 0)
            {
                // Standalone SQL: no procedure wrapper to extract.
                return originalScript.Trim();
            }

            if (procedures.Count != 1)
            {
                throw new NotSupportedException(
                    "Only one stored procedure per input script is supported.");
            }

            var statementList = procedures[0].StatementList;

            if (statementList is null || statementList.Statements.Count == 0)
                return string.Empty;

            var statements = statementList.Statements;

            var first = statements[0];
            var last = statements[^1];

            var start = first.StartOffset;
            var end = last.StartOffset + last.FragmentLength;

            if (start < 0 || end > originalScript.Length || start >= end)
            {
                throw new InvalidOperationException(
                    "Invalid statement boundaries returned by ScriptDom.");
            }

            return originalScript[start..end].Trim();
        }

        public SqlBodyExtractionResult ExtractWithRange(
    TSqlFragment fragment,
    string originalScript)
        {
            if (fragment is not TSqlScript script)
                throw new InvalidOperationException("Invalid SQL script.");

            var procedureBody = script.Batches
                .SelectMany(batch => batch.Statements)
                .OfType<ProcedureStatementBody>()
                .FirstOrDefault();

            if (procedureBody == null)
                throw new InvalidOperationException(
                    "Stored procedure body not found.");

            var statements = procedureBody.StatementList.Statements;

            if (statements.Count == 0)
                throw new InvalidOperationException(
                    "Stored procedure body is empty.");

            var firstStatement = statements[0];
            var lastStatement = statements[statements.Count - 1];

            var startOffset = firstStatement.StartOffset;

            var endOffset =
                lastStatement.StartOffset + lastStatement.FragmentLength;

            var length = endOffset - startOffset;

            return new SqlBodyExtractionResult
            {
                SqlBody = originalScript.Substring(startOffset, length),
                StartOffset = startOffset,
                Length = length
            };
        }

        public SqlBodyExtractionResult ExtractWithRangeOld(
   TSqlFragment fragment,
   string originalScript)
        {
            if (fragment is not TSqlScript script)
                throw new InvalidOperationException("Invalid SQL script.");

            var procedureBody = script.Batches
                .SelectMany(batch => batch.Statements)
                .Select(statement => statement switch
                {
                    CreateProcedureStatement create => create.StatementList,
                    AlterProcedureStatement alter => alter.StatementList,
                    _ => null
                })
                .FirstOrDefault(body => body != null);

            if (procedureBody == null)
                throw new InvalidOperationException(
                    "Stored procedure body not found.");

            var statements = procedureBody.Statements;

            if (statements.Count == 0)
                throw new InvalidOperationException(
                    "Stored procedure body is empty.");

            var firstStatement = statements[0];
            var lastStatement = statements[statements.Count - 1];

            var startOffset = firstStatement.StartOffset;

            var endOffset =
                lastStatement.StartOffset + lastStatement.FragmentLength;

            var length = endOffset - startOffset;

            return new SqlBodyExtractionResult
            {
                SqlBody = originalScript.Substring(startOffset, length),
                StartOffset = startOffset,
                Length = length
            };
        }
        //    public SqlBodyExtractionResult ExtractWithRange(
        //ProcedureStatementBody procedureBody,
        //string originalScript)
        //    {
        //        var statements = procedureBody.StatementList.Statements;

        //        if (statements.Count == 0)
        //        {
        //            throw new InvalidOperationException(
        //                "Stored procedure body is empty.");
        //        }

        //        var firstStatement = statements[0];
        //        var lastStatement = statements[statements.Count - 1];

        //        var startOffset = firstStatement.StartOffset;

        //        var endOffset =
        //            lastStatement.StartOffset + lastStatement.FragmentLength;

        //        var length = endOffset - startOffset;

        //        return new SqlBodyExtractionResult
        //        {
        //            SqlBody = originalScript.Substring(startOffset, length),
        //            StartOffset = startOffset,
        //            Length = length
        //        };
        //    }
    }
}

```

## File: `Parsing/SqlParameterExtractor.cs`

### Description
Original file content is shown in the code block below.

### Content

```cs
 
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
```

## File: `Parsing/SqlParameterResolver.cs`

### Description
Original file content is shown in the code block below.

### Content

```cs
using GenerateDynamicSql.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Parsing;
/// <summary>
/// یکپارچه‌سازی و تطبیق پارامترها (Parameter Resolution).
/// </summary>
public sealed class SqlParameterResolver
{
    public SqlParameterResolutionResult Resolve(
        SqlVariableDiscoveryResult discovery,
        IReadOnlyList<SqlParameterDefinition> procedureParameters,
        IReadOnlyList<SqlParameterDefinition> additionalParameters)
    {
        ArgumentNullException.ThrowIfNull(discovery);
        ArgumentNullException.ThrowIfNull(procedureParameters);
        ArgumentNullException.ThrowIfNull(additionalParameters);

        var errors = new List<string>();

        var comparer = StringComparer.OrdinalIgnoreCase;

        var localNames = discovery.LocalVariables
            .Select(x => x.Name)
            .ToHashSet(comparer);

        var procedureNames = procedureParameters
            .Select(x => x.Name)
            .ToHashSet(comparer);

        var requiredExternalNames = discovery.ReferencedVariables
            .Where(name =>
                !localNames.Contains(name) &&
                !procedureNames.Contains(name))
            .ToHashSet(comparer);

        // Check duplicate additional definitions.
        var duplicateAdditionalNames = additionalParameters
            .GroupBy(x => x.Name, comparer)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key);

        foreach (var name in duplicateAdditionalNames)
            errors.Add($"Duplicate additional parameter definition: {name}");

        // Additional definitions must not duplicate SP parameters.
        foreach (var parameter in additionalParameters)
        {
            if (procedureNames.Contains(parameter.Name))
            {
                errors.Add(
                    $"Parameter {parameter.Name} is already defined in the stored procedure.");
            }
        }

        var additionalNames = additionalParameters
            .Select(x => x.Name)
            .ToHashSet(comparer);

        // Find missing definitions.
        foreach (var name in requiredExternalNames)
        {
            if (!additionalNames.Contains(name))
            {
                errors.Add(
                    $"No parameter definition was provided for {name}.");
            }
        }

        // Find unnecessary additional definitions.
        foreach (var name in additionalNames)
        {
            if (!requiredExternalNames.Contains(name))
            {
                errors.Add(
                    $"Additional parameter {name} is not referenced in the SQL script.");
            }
        }

        var resolvedParameters = procedureParameters
            .Concat(
                additionalParameters.Where(
                    x => requiredExternalNames.Contains(x.Name)))
            .ToList();

        return new SqlParameterResolutionResult
        {
            Parameters = resolvedParameters,
            Errors = errors
        };
    }
}
```

## File: `Parsing/SqlReturnStatementDetector.cs`

### Description
Original file content is shown in the code block below.

### Content

```cs

using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace GenerateDynamicSql.Parsing; 
public sealed class SqlReturnStatementDetector
{
    public bool ContainsReturn(string sqlBody)
    {
        if (string.IsNullOrWhiteSpace(sqlBody))
            throw new ArgumentException(
                "SQL body cannot be empty.",
                nameof(sqlBody));

        var parser = new TSql160Parser(
            initialQuotedIdentifiers: true);

        using var reader = new StringReader(sqlBody);

        var fragment = parser.Parse(reader, out var errors);

        if (errors.Count > 0)
        {
            throw new InvalidOperationException(
                "Could not analyze RETURN statements: " +
                string.Join(
                    "; ",
                    errors.Select(e => e.Message)));
        }

        var visitor = new ReturnStatementVisitor();

        fragment.Accept(visitor);

        return visitor.HasReturn;
    }

    private sealed class ReturnStatementVisitor : TSqlFragmentVisitor
    {
        public bool HasReturn { get; private set; }

        public override void ExplicitVisit(ReturnStatement node)
        {
            HasReturn = true;
        }
    }
} 

```

## File: `Parsing/SqlReturnStatementRewriter.cs`

### Description
Original file content is shown in the code block below.

### Content

```cs

using Microsoft.SqlServer.TransactSql.ScriptDom;
using System.Text; 

namespace GenerateDynamicSql.Parsing;

public sealed class SqlReturnStatementRewriter
{
    //private const string ReturnVariable = "@__GeneratedReturnValue";

    public string Rewrite(string sqlBody, string returnVariable)
    {
        if (string.IsNullOrWhiteSpace(sqlBody))
            throw new ArgumentException(
                "SQL body cannot be empty.",
                nameof(sqlBody));

        var parser = new TSql160Parser(
            initialQuotedIdentifiers: true);

        using var reader = new StringReader(sqlBody);

        var fragment = parser.Parse(reader, out var errors);

        if (errors.Count > 0)
        {
            throw new InvalidOperationException(
                "Could not analyze RETURN statements: " +
                string.Join("; ", errors.Select(e => e.Message)));
        }

        var visitor = new ReturnStatementVisitor();

        fragment.Accept(visitor);

        if (visitor.Statements.Count == 0)
            return sqlBody;

        //var replacements = visitor.Statements
        //    .Select(statement =>
        //    {
        //        var start = statement.StartOffset;

        //        if (statement.Expression == null)
        //        {
        //            return new Replacement(
        //                start,
        //                6,
        //                $"SET {ReturnVariable} = 0; RETURN");
        //        }

        //        var expression = statement.Expression;

        //        var expressionText = sqlBody.Substring(
        //            expression.StartOffset,
        //            expression.FragmentLength);

        //        var length =
        //            expression.StartOffset +
        //            expression.FragmentLength -
        //            start;

        //        return new Replacement(
        //            start,
        //            length,
        //            $"SET {ReturnVariable} = {expressionText}; RETURN");
        //    })
        //    .OrderByDescending(x => x.Start)
        //    .ToList();
        var replacements = visitor.Statements
            .Select(statement =>
            {
                var start = statement.StartOffset;
                var length = statement.FragmentLength;

                if (statement.Expression == null)
                {
                    return new Replacement(
                        start,
                        length,
                        "BEGIN " +
                        $"SET {returnVariable} = 0; " +
                        "RETURN; " +
                        "END");
                }

                var expression = statement.Expression;

                var expressionText = sqlBody.Substring(
                    expression.StartOffset,
                    expression.FragmentLength);

                return new Replacement(
                    start,
                    length,
                    "BEGIN " +
                  $"SET {returnVariable} = {expressionText}; " +
                    "RETURN; " +
                    "END");
            })
            .OrderByDescending(x => x.Start)
            .ToList();
        var result = new StringBuilder(sqlBody);

        foreach (var replacement in replacements)
        {
            result.Remove(replacement.Start, replacement.Length);

            result.Insert(
                replacement.Start,
                replacement.Text);
        }

        return result.ToString();
    }

    private sealed class ReturnStatementVisitor : TSqlFragmentVisitor
    {
        public List<ReturnStatement> Statements { get; } = new();

        public override void ExplicitVisit(ReturnStatement node)
        {
            Statements.Add(node);
        }
    }

    private sealed record Replacement(
        int Start,
        int Length,
        string Text);
}

```

## File: `Parsing/SqlScriptParser.cs`

### Description
Original file content is shown in the code block below.

### Content

```cs
 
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

```

## File: `Parsing/SqlVariableDiscovery.cs`

### Description
Original file content is shown in the code block below.

### Content

```cs
using GenerateDynamicSql.Models;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Parsing;

public sealed class SqlVariableDiscovery
{
    public SqlVariableDiscoveryResult Discover(TSqlFragment fragment)
    {
        ArgumentNullException.ThrowIfNull(fragment);

        var visitor = new VariableVisitor();
        fragment.Accept(visitor);

        var localVariables = visitor.Declarations
            .Select(x => new SqlLocalVariable
            {
                Name = x.VariableName.Value,
                DataType = GenerateDataType(x.DataType)
            })
            .ToList();

        var declaredNames = localVariables
            .Select(x => x.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var referencedNames = visitor.References
            .Where(name => !name.StartsWith("@@", StringComparison.Ordinal))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var unresolved = referencedNames
            .Where(name => !declaredNames.Contains(name))
            .ToList();

        return new SqlVariableDiscoveryResult
        {
            LocalVariables = localVariables,
            ReferencedVariables = referencedNames,
            UnresolvedVariables = unresolved
        };
    }

    private static string GenerateDataType(DataTypeReference dataType)
    {
        var generator = new Sql160ScriptGenerator();
        generator.GenerateScript(dataType, out var result);

        return result;
    }

    private sealed class VariableVisitor : TSqlFragmentVisitor
    {
        public List<DeclareVariableElement> Declarations { get; } = [];

        public List<string> References { get; } = [];

        public override void ExplicitVisit(DeclareVariableStatement node)
        {
            Declarations.AddRange(node.Declarations);
            base.ExplicitVisit(node);
        }

        public override void ExplicitVisit(VariableReference node)
        {
            References.Add(node.Name);
            base.ExplicitVisit(node);
        }
    }
}
```
