using GenerateDynamicSql.Models.DynamicSql;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace GenerateDynamicSql.Generation.DynamicSql
{
    /// <summary>
    /// Performs output-side syntax and structural validation before any
    /// generated SQL is returned. This validator never executes SQL and never
    /// contacts a database; successful re-parsing is a syntax/structural check,
    /// not a semantic proof.
    /// </summary>
    internal sealed class DynamicSqlOutputValidator
    {
        private readonly DynamicSqlScopeSensitivityScanner _scanner = new();

        public bool Validate(
            DynamicSqlGenerationRequest request,
            DynamicSqlStructurePlan structurePlan,
            DynamicSqlParameterPlan parameterPlan,
            DynamicSqlScanResult scan,
            DynamicSqlAssemblyResult assembly,
            ICollection<DynamicSqlGenerationDiagnostic> diagnostics)
        {
            var generatedSql = assembly.GeneratedSql;
            var failures = new List<DynamicSqlGenerationDiagnostic>();
            var fragment = DynamicSqlSourceCorrespondence.ParseSql(
                generatedSql,
                out var parseErrors);

            if (parseErrors.Count != 0)
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputParseFailure,
                    "Generated script failed to parse: " +
                    DynamicSqlSourceCorrespondence.FormatParseErrors(parseErrors),
                    "GeneratedScript"));

                diagnostics.Add(failures[0]);
                return false;
            }

            if (fragment is not TSqlScript script)
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    "Generated script did not parse as a T-SQL script.",
                    "GeneratedScript"));
                diagnostics.Add(failures[0]);
                return false;
            }

            if (!ValidatePreservedSlices(
                    request,
                    structurePlan,
                    assembly,
                    failures))
            {
                AddAll(diagnostics, failures);
                return false;
            }

            var topLevelStatements = script.Batches
                .SelectMany(batch => batch.Statements)
                .ToList();

            if (topLevelStatements.Count != 1 ||
                topLevelStatements[0] is not ProcedureStatementBody generatedProcedure)
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    "Generated script must contain exactly one stored procedure wrapper and no other top-level statements.",
                    "ProcedureWrapper"));
                AddAll(diagnostics, failures);
                return false;
            }

            if (generatedProcedure.ProcedureReference?.Name == null ||
                !string.Equals(
                    generatedProcedure.ProcedureReference.Name.BaseIdentifier?.Value,
                    request.Procedure.ProcedureName,
                    StringComparison.OrdinalIgnoreCase) ||
                (request.Procedure.SchemaName != null &&
                 !string.Equals(
                     generatedProcedure.ProcedureReference.Name.SchemaIdentifier?.Value,
                     request.Procedure.SchemaName,
                     StringComparison.OrdinalIgnoreCase)))
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    "Generated procedure header identity no longer matches the requested procedure metadata.",
                    "ProcedureHeader"));
                AddAll(diagnostics, failures);
                return false;
            }

            var statements = generatedProcedure.StatementList?.Statements;

            if (statements == null || statements.Count != 3)
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    "Generated procedure body must consist of exactly three wrapper statements: declaration, assignment, and sp_executesql execution.",
                    "WrapperShape"));
                AddAll(diagnostics, failures);
                return false;
            }

            string? decodedBody = null;

            ValidateDeclaration(
                statements[0],
                parameterPlan,
                scan,
                failures);

            ValidateAssignment(
                statements[1],
                parameterPlan,
                structurePlan,
                assembly,
                failures,
                out decodedBody);

            ValidateExecution(
                statements[2],
                parameterPlan,
                failures);

            ValidateParameterPlanInvariants(
                parameterPlan,
                scan,
                failures);

            if (decodedBody != null)
            {
                ValidateInnerSql(
                    decodedBody,
                    structurePlan,
                    parameterPlan,
                    scan,
                    failures);
            }

            if (failures.Count != 0)
            {
                AddAll(diagnostics, failures);
                return false;
            }

            return true;
        }

        private static bool ValidatePreservedSlices(
            DynamicSqlGenerationRequest request,
            DynamicSqlStructurePlan structurePlan,
            DynamicSqlAssemblyResult assembly,
            ICollection<DynamicSqlGenerationDiagnostic> failures)
        {
            if (!string.Equals(
                    structurePlan.Header + structurePlan.Body + structurePlan.Suffix,
                    request.OriginalScript,
                    StringComparison.Ordinal) ||
                !string.Equals(
                    structurePlan.Header + structurePlan.Body + structurePlan.Suffix,
                    structurePlan.OriginalScript,
                    StringComparison.Ordinal))
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    "Structure plan slices do not reproduce OriginalScript byte-for-byte.",
                    "SourceSlices"));
                return false;
            }

            var generated = assembly.GeneratedSql;
            var expectedLength =
                structurePlan.Header.Length +
                assembly.WrapperText.Length +
                structurePlan.Suffix.Length;

            if (generated.Length != expectedLength ||
                !generated.StartsWith(structurePlan.Header, StringComparison.Ordinal) ||
                string.CompareOrdinal(
                    generated,
                    structurePlan.Header.Length,
                    assembly.WrapperText,
                    0,
                    assembly.WrapperText.Length) != 0 ||
                !generated.EndsWith(structurePlan.Suffix, StringComparison.Ordinal))
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    "Generated script does not equal preserved header + generated wrapper + preserved suffix.",
                    "SourceSlices"));
                return false;
            }

            return true;
        }

        private static void ValidateDeclaration(
            TSqlStatement statement,
            DynamicSqlParameterPlan parameterPlan,
            DynamicSqlScanResult scan,
            ICollection<DynamicSqlGenerationDiagnostic> failures)
        {
            if (statement is not DeclareVariableStatement declaration ||
                declaration.Declarations == null ||
                declaration.Declarations.Count != 1)
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    "The first wrapper statement must declare exactly one dynamic SQL variable.",
                    "Declaration"));
                return;
            }

            var element = declaration.Declarations[0];

            if (!string.Equals(
                    element.VariableName?.Value,
                    parameterPlan.SqlVariableName,
                    StringComparison.Ordinal))
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    $"The wrapper declares '{element.VariableName?.Value ?? "<none>"}' instead of the planned '{parameterPlan.SqlVariableName}'.",
                    "Declaration"));
            }

            if (element.DataType is not SqlDataTypeReference sqlType ||
                !IsNVarCharMaxType(sqlType) ||
                element.Value != null)
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    "The generated dynamic SQL variable must be declared as NVARCHAR(MAX) with no initializer.",
                    "Declaration"));
            }

            if (scan.AllDiscoveredNames.Contains(parameterPlan.SqlVariableName))
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    $"Generated dynamic SQL variable '{parameterPlan.SqlVariableName}' collides with a source parameter/variable/identifier name.",
                    "Declaration"));
            }
        }

        private static void ValidateAssignment(
            TSqlStatement statement,
            DynamicSqlParameterPlan parameterPlan,
            DynamicSqlStructurePlan structurePlan,
            DynamicSqlAssemblyResult assembly,
            ICollection<DynamicSqlGenerationDiagnostic> failures,
            out string? decodedBody)
        {
            decodedBody = null;

            if (statement is not SetVariableStatement assignment ||
                assignment.CursorDefinition != null ||
                assignment.Expression == null ||
                !string.Equals(
                    assignment.Variable?.Name,
                    parameterPlan.SqlVariableName,
                    StringComparison.Ordinal))
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    "The second wrapper statement must assign the generated dynamic SQL variable from a constant national literal expression.",
                    "Assignment"));
                return;
            }

            if (assignment.Expression.StartOffset != assembly.BodyLiteralStartOffset ||
                assignment.Expression.FragmentLength != assembly.BodyLiteralLength)
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    "The assignment expression span does not match the planned embedded body literal region.",
                    "Assignment"));
            }

            if (!TryDecodeNationalLiteralExpression(
                    assignment.Expression,
                    out var decoded))
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    "The dynamic SQL assignment is not composed exclusively of adjacent national string literals joined by '+'.",
                    "Assignment"));
                return;
            }

            if (!string.Equals(decoded, structurePlan.Body, StringComparison.Ordinal))
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    "Decoded dynamic SQL body does not equal the original preserved body byte-for-byte.",
                    "BodyPreservation"));
                return;
            }

            decodedBody = decoded;
        }

        private static void ValidateExecution(
            TSqlStatement statement,
            DynamicSqlParameterPlan parameterPlan,
            ICollection<DynamicSqlGenerationDiagnostic> failures)
        {
            if (statement is not ExecuteStatement execute ||
                execute.ExecuteSpecification == null)
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    "The third wrapper statement must be a single sys.sp_executesql EXECUTE statement.",
                    "Execution"));
                return;
            }

            var specification = execute.ExecuteSpecification;

            if (specification.Variable != null ||
                specification.ExecuteContext != null ||
                specification.ExecutableEntity is not ExecutableProcedureReference procedureReference ||
                procedureReference.ProcedureReference == null ||
                procedureReference.ProcedureReference.ProcedureVariable != null ||
                procedureReference.ProcedureReference.ProcedureReference?.Name == null)
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    "The wrapper execution must directly call sys.sp_executesql without EXECUTE AS, return-value capture, or a variable procedure name.",
                    "Execution"));
                return;
            }

            var name = procedureReference.ProcedureReference.ProcedureReference.Name;

            if (name.ServerIdentifier != null ||
                name.DatabaseIdentifier != null ||
                !IsSpExecuteSqlName(name))
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    "The wrapper may call only sys.sp_executesql (or unqualified sp_executesql).",
                    "Execution"));
                return;
            }

            var parameters = procedureReference.Parameters;
            var expectedCount = parameterPlan.Parameters.Count == 0
                ? 1
                : 2 + parameterPlan.Parameters.Count;

            if (parameters == null || parameters.Count != expectedCount)
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    $"The sp_executesql call has {(parameters?.Count ?? 0)} argument(s); expected {expectedCount}.",
                    "Execution"));
                return;
            }

            var sqlArgument = parameters[0];

            if (sqlArgument.Variable != null ||
                sqlArgument.IsOutput ||
                sqlArgument.ParameterValue is not VariableReference sqlReference ||
                !string.Equals(
                    sqlReference.Name,
                    parameterPlan.SqlVariableName,
                    StringComparison.Ordinal))
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    "The first sp_executesql argument must be the generated dynamic SQL variable.",
                    "Execution"));
                return;
            }

            if (parameterPlan.Parameters.Count == 0)
                return;

            var definitionsArgument = parameters[1];

            if (definitionsArgument.Variable != null ||
                definitionsArgument.IsOutput ||
                definitionsArgument.ParameterValue == null ||
                !TryDecodeNationalLiteralExpression(
                    definitionsArgument.ParameterValue,
                    out var definitionsText) ||
                !string.Equals(
                    definitionsText,
                    parameterPlan.DefinitionsText,
                    StringComparison.Ordinal))
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    "The second sp_executesql argument must be a constant national literal exactly equal to the planned parameter definitions text.",
                    "Execution"));
                return;
            }

            if (!ValidateDefinitionsText(definitionsText, parameterPlan, failures))
                return;

            for (var i = 0; i < parameterPlan.Parameters.Count; i++)
            {
                var expected = parameterPlan.Parameters[i];
                var binding = parameters[2 + i];

                if (!string.Equals(
                        binding.Variable?.Name,
                        expected.Name,
                        StringComparison.Ordinal) ||
                    binding.IsOutput != expected.IsOutput ||
                    binding.ParameterValue is not VariableReference bindingReference ||
                    !string.Equals(
                        bindingReference.Name,
                        expected.Name,
                        StringComparison.Ordinal))
                {
                    failures.Add(CreateFailure(
                        DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                        $"The sp_executesql binding for parameter '{expected.Name}' must be '{expected.Name} = {expected.Name}{(expected.IsOutput ? " OUTPUT" : string.Empty)}' in plan order.",
                        "ParameterBinding"));
                    return;
                }
            }
        }

        private static bool ValidateDefinitionsText(
            string definitionsText,
            DynamicSqlParameterPlan parameterPlan,
            ICollection<DynamicSqlGenerationDiagnostic> failures)
        {
            if (parameterPlan.Parameters.Count == 0)
                return true;

            if (!DynamicSqlSourceCorrespondence.TryParseProcedureSnippet(
                    definitionsText,
                    out var parsed,
                    out var errors) ||
                parsed == null)
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    "sp_executesql parameter definitions could not be re-parsed: " +
                    DynamicSqlSourceCorrespondence.FormatParseErrors(errors),
                    "ParameterDefinitions"));
                return false;
            }

            if (parsed.Parameters.Count != parameterPlan.Parameters.Count)
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    "sp_executesql parameter definition count does not match the parameter plan.",
                    "ParameterDefinitions"));
                return false;
            }

            for (var i = 0; i < parameterPlan.Parameters.Count; i++)
            {
                var expected = parameterPlan.Parameters[i];
                var actual = parsed.Parameters[i];
                var actualTypeText = actual.DataType == null
                    ? string.Empty
                    : DynamicSqlSourceCorrespondence.GenerateFragmentText(actual.DataType);

                if (!string.Equals(
                        actual.VariableName?.Value,
                        expected.Name,
                        StringComparison.Ordinal) ||
                    !string.Equals(
                        actualTypeText,
                        expected.DataTypeText,
                        StringComparison.Ordinal) ||
                    (actual.Modifier == ParameterModifier.Output) != expected.IsOutput ||
                    actual.IsVarying)
                {
                    failures.Add(CreateFailure(
                        DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                        $"sp_executesql definition {i + 1} does not match planned parameter '{expected.Name}' name/type/OUTPUT metadata.",
                        "ParameterDefinitions"));
                    return false;
                }
            }

            return true;
        }

        private static void ValidateParameterPlanInvariants(
            DynamicSqlParameterPlan parameterPlan,
            DynamicSqlScanResult scan,
            ICollection<DynamicSqlGenerationDiagnostic> failures)
        {
            if (parameterPlan.ParameterInfos.Count != parameterPlan.Parameters.Count)
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    "Generated parameter metadata count does not match the parameter plan.",
                    "ParameterPlan"));
                return;
            }

            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var entry in parameterPlan.Parameters)
            {
                if (!names.Add(entry.Name))
                {
                    failures.Add(CreateFailure(
                        DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                        $"Generated parameter plan contains duplicate name '{entry.Name}'.",
                        "ParameterPlan"));
                    return;
                }

                if (!DynamicSqlSourceCorrespondence.IsValidSqlVariableName(entry.Name))
                {
                    failures.Add(CreateFailure(
                        DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                        $"Generated parameter plan contains invalid name '{entry.Name}'.",
                        "ParameterPlan"));
                    return;
                }
            }

            var referenced = new HashSet<string>(
                scan.VariableReferences.Select(r => r.Name),
                StringComparer.OrdinalIgnoreCase);
            var procedureParameterNames = new HashSet<string>(
                scan.ProcedureParameters.Select(p => p.Name),
                StringComparer.OrdinalIgnoreCase);

            foreach (var entry in parameterPlan.Parameters)
            {
                if (!referenced.Contains(entry.Name) ||
                    !procedureParameterNames.Contains(entry.Name))
                {
                    failures.Add(CreateFailure(
                        DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                        $"Planned parameter '{entry.Name}' is not a referenced procedure parameter.",
                        "ParameterPlan"));
                    return;
                }
            }

            foreach (var name in procedureParameterNames)
            {
                if (referenced.Contains(name) && !names.Contains(name))
                {
                    failures.Add(CreateFailure(
                        DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                        $"Referenced procedure parameter '{name}' is missing from the generated sp_executesql parameter plan.",
                        "ParameterPlan"));
                    return;
                }
            }
        }

        private void ValidateInnerSql(
            string decodedBody,
            DynamicSqlStructurePlan structurePlan,
            DynamicSqlParameterPlan parameterPlan,
            DynamicSqlScanResult scan,
            ICollection<DynamicSqlGenerationDiagnostic> failures)
        {
            if (!string.Equals(decodedBody, structurePlan.Body, StringComparison.Ordinal))
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.InnerSqlValidationFailure,
                    "Inner dynamic SQL text does not equal the original preserved procedure body.",
                    "InnerSql"));
                return;
            }

            var fragment = DynamicSqlSourceCorrespondence.ParseSql(
                decodedBody,
                out var parseErrors);

            if (parseErrors.Count != 0)
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.InnerSqlValidationFailure,
                    "Embedded dynamic SQL failed to parse: " +
                    DynamicSqlSourceCorrespondence.FormatParseErrors(parseErrors),
                    "InnerSql"));
                return;
            }

            if (fragment is not TSqlScript)
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.InnerSqlValidationFailure,
                    "Embedded dynamic SQL did not parse as a T-SQL script.",
                    "InnerSql"));
                return;
            }

            var innerScan = _scanner.ScanInner(
                decodedBody,
                scan.ProcedureParameters);

            if (innerScan.HasBlockingDiagnostics)
            {
                var blocking = innerScan.Diagnostics
                    .Where(d => d.RequiresManualReview ||
                                d.Severity == DynamicSqlDiagnosticSeverity.Error)
                    .Take(5)
                    .Select(d => d.Code + ": " + d.Message)
                    .ToList();

                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.InnerSqlValidationFailure,
                    "Embedded dynamic SQL failed the Section 8A scope-sensitivity/closure re-scan: " +
                    string.Join(" | ", blocking),
                    "InnerSql"));
                return;
            }

            var referenced = new HashSet<string>(
                innerScan.VariableReferences.Select(r => r.Name),
                StringComparer.OrdinalIgnoreCase);
            var planned = new HashSet<string>(
                parameterPlan.Parameters.Select(p => p.Name),
                StringComparer.OrdinalIgnoreCase);

            foreach (var name in referenced)
            {
                if (planned.Contains(name))
                    continue;

                if (innerScan.BodyDeclarations.Any(d =>
                        string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                if (innerScan.ProcedureParameters.Any(p =>
                        string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
                {
                    // Unreferenced-in-plan procedure parameter reference is a
                    // closure error; referenced parameters must be planned.
                    failures.Add(CreateFailure(
                        DynamicSqlDiagnosticCodes.InnerSqlValidationFailure,
                        $"Embedded dynamic SQL references procedure parameter '{name}' that is not declared/bound by the generated sp_executesql plan.",
                        "InnerSql"));
                    return;
                }
            }
        }

        private static bool TryDecodeNationalLiteralExpression(
            ScalarExpression? expression,
            out string decoded)
        {
            if (TryDecode(expression, out var builder))
            {
                decoded = builder.ToString();
                return true;
            }

            decoded = string.Empty;
            return false;
        }

        private static bool TryDecode(
            ScalarExpression? expression,
            out System.Text.StringBuilder builder)
        {
            builder = new System.Text.StringBuilder();

            if (expression is StringLiteral literal)
            {
                if (!literal.IsNational || literal.Value == null)
                    return false;

                builder.Append(literal.Value);
                return true;
            }

            if (expression is BinaryExpression binary &&
                binary.BinaryExpressionType == BinaryExpressionType.Add &&
                TryDecode(binary.FirstExpression, out var left) &&
                TryDecode(binary.SecondExpression, out var right))
            {
                builder.Append(left);
                builder.Append(right);
                return true;
            }

            return false;
        }

        private static bool IsSpExecuteSqlName(SchemaObjectName name)
        {
            var identifiers = name.Identifiers;

            if (identifiers == null || identifiers.Count == 0)
                return false;

            if (identifiers.Count == 1)
            {
                return string.Equals(
                    identifiers[0].Value,
                    "sp_executesql",
                    StringComparison.OrdinalIgnoreCase);
            }

            if (identifiers.Count == 2)
            {
                return string.Equals(
                           identifiers[0].Value,
                           "sys",
                           StringComparison.OrdinalIgnoreCase) &&
                       string.Equals(
                           identifiers[1].Value,
                           "sp_executesql",
                           StringComparison.OrdinalIgnoreCase);
            }

            return false;
        }

        private static bool IsNVarCharMaxType(SqlDataTypeReference sqlType)
        {
            if (sqlType.SqlDataTypeOption != SqlDataTypeOption.NVarChar ||
                sqlType.Parameters == null ||
                sqlType.Parameters.Count != 1)
            {
                return false;
            }

            var parameter = sqlType.Parameters[0];

            return parameter is MaxLiteral ||
                   string.Equals(
                       parameter.Value,
                       "MAX",
                       StringComparison.OrdinalIgnoreCase);
        }

        private static DynamicSqlGenerationDiagnostic CreateFailure(
            string code,
            string message,
            string constructName)
        {
            return DynamicSqlDiagnosticsBuilder.CreateFailure(
                code,
                message,
                DynamicSqlDiagnosticKind.OutputValidation,
                constructName);
        }

        private static void AddAll(
            ICollection<DynamicSqlGenerationDiagnostic> diagnostics,
            IEnumerable<DynamicSqlGenerationDiagnostic> failures)
        {
            foreach (var failure in failures)
                diagnostics.Add(failure);
        }
    }
}
