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
                    failures) ||
                !ValidateSourceMappings(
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
            var hasParameters = parameterPlan.Parameters.Count > 0;
            var expectedStatementCount = hasParameters ? 5 : 3;

            if (statements == null || statements.Count != expectedStatementCount)
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    hasParameters
                        ? "Generated procedure body must consist of exactly five wrapper statements: two declarations, dynamic SQL assignment, parameter-definition assignment, and sp_executesql execution."
                        : "Generated procedure body must consist of exactly three wrapper statements: declaration, assignment, and sp_executesql execution.",
                    "WrapperShape"));
                AddAll(diagnostics, failures);
                return false;
            }

            string? decodedBody = null;

            ValidateDeclaration(
                statements[0],
                parameterPlan.SqlVariableName,
                scan,
                failures,
                "Declaration");

            if (!hasParameters)
            {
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
            }
            else
            {
                if (string.IsNullOrWhiteSpace(parameterPlan.ParametersVariableName))
                {
                    failures.Add(CreateFailure(
                        DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                        "The parameter plan with parameters has no generated parameter-definitions variable name.",
                        "ParameterDefinitionsDeclaration"));
                }
                else
                {
                    ValidateDeclaration(
                        statements[1],
                        parameterPlan.ParametersVariableName!,
                        scan,
                        failures,
                        "ParameterDefinitionsDeclaration");
                }

                ValidateAssignment(
                    statements[2],
                    parameterPlan,
                    structurePlan,
                    assembly,
                    failures,
                    out decodedBody);

                ValidateParametersAssignment(
                    statements[3],
                    parameterPlan,
                    assembly,
                    failures);

                ValidateExecution(
                    statements[4],
                    parameterPlan,
                    failures);
            }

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
            var script = structurePlan.OriginalScript;
            var bodyStart = structurePlan.BodyStartOffset;
            var bodyLength = structurePlan.BodyLength;

            if (script == null ||
                bodyStart < 0 ||
                bodyLength <= 0 ||
                bodyStart > script.Length ||
                bodyLength > script.Length - bodyStart ||
                structurePlan.HeaderLength != structurePlan.Header.Length ||
                structurePlan.BodyLength != structurePlan.Body.Length ||
                structurePlan.SuffixStartOffset != bodyStart + bodyLength ||
                structurePlan.SuffixLength != structurePlan.Suffix.Length ||
                !string.Equals(
                    structurePlan.Header,
                    script[..bodyStart],
                    StringComparison.Ordinal) ||
                !string.Equals(
                    structurePlan.Body,
                    script.Substring(bodyStart, bodyLength),
                    StringComparison.Ordinal) ||
                !string.Equals(
                    structurePlan.Suffix,
                    script[(bodyStart + bodyLength)..],
                    StringComparison.Ordinal) ||
                !string.Equals(
                    structurePlan.Header + structurePlan.Body + structurePlan.Suffix,
                    request.OriginalScript,
                    StringComparison.Ordinal) ||
                !string.Equals(
                    structurePlan.Header + structurePlan.Body + structurePlan.Suffix,
                    script,
                    StringComparison.Ordinal))
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    "Structure plan slices and offsets do not reproduce OriginalScript byte-for-byte.",
                    "SourceSlices"));
                return false;
            }

            var requested = request.Procedure;
            var original = request.OriginalScript;

            if (requested == null ||
                original == null ||
                requested.BodyStartOffset != bodyStart ||
                requested.BodyLength != bodyLength ||
                !string.Equals(
                    original.Substring(bodyStart, bodyLength),
                    structurePlan.Body,
                    StringComparison.Ordinal))
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    "Request body span does not correspond to the complete preserved procedure body.",
                    "SourceSlices"));
                return false;
            }

            var generated = assembly.GeneratedSql;
            var expectedLength =
                structurePlan.Header.Length +
                assembly.WrapperText.Length +
                structurePlan.Suffix.Length;

            if (generated == null ||
                generated.Length != expectedLength ||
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

        private static bool ValidateSourceMappings(
            DynamicSqlStructurePlan structurePlan,
            DynamicSqlAssemblyResult assembly,
            ICollection<DynamicSqlGenerationDiagnostic> failures)
        {
            var mappings = assembly.SourceMappings;

            if (mappings == null)
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    "Source mappings collection must not be null.",
                    "SourceMappings"));
                return false;
            }

            if (mappings.Count == 0)
                return true;

            var generated = assembly.GeneratedSql;
            var script = structurePlan.OriginalScript;

            if (generated == null || script == null)
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    "Source mappings cannot be validated without generated and original script text.",
                    "SourceMappings"));
                return false;
            }

            foreach (var mapping in mappings)
            {
                if (mapping == null ||
                    mapping.GeneratedStartOffset < 0 ||
                    mapping.GeneratedLength < 0 ||
                    mapping.GeneratedStartOffset > generated.Length ||
                    mapping.GeneratedLength > generated.Length - mapping.GeneratedStartOffset ||
                    (mapping.OriginalStartOffset.HasValue != mapping.OriginalLength.HasValue))
                {
                    failures.Add(CreateFailure(
                        DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                        "A source mapping has invalid bounds or an incomplete original span.",
                        "SourceMappings"));
                    return false;
                }

                if (mapping.OriginalStartOffset.HasValue &&
                    (!mapping.OriginalLength.HasValue ||
                     mapping.OriginalStartOffset.Value < 0 ||
                     mapping.OriginalLength.Value < 0 ||
                     mapping.OriginalStartOffset.Value > script.Length ||
                     mapping.OriginalLength.Value >
                     script.Length - mapping.OriginalStartOffset.Value))
                {
                    failures.Add(CreateFailure(
                        DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                        "A source mapping original span lies outside OriginalScript.",
                        "SourceMappings"));
                    return false;
                }
            }

            var headers = mappings
                .Where(m => m != null && m.Kind == DynamicSqlSourceMappingKind.PreservedHeader)
                .ToList();
            var wrappers = mappings
                .Where(m => m != null && m.Kind == DynamicSqlSourceMappingKind.GeneratedWrapper)
                .ToList();
            var bodies = mappings
                .Where(m => m != null && m.Kind == DynamicSqlSourceMappingKind.PreservedBodyEmbedded)
                .ToList();
            var suffixes = mappings
                .Where(m => m != null && m.Kind == DynamicSqlSourceMappingKind.PreservedSuffix)
                .ToList();

            var expectedMappingCount = structurePlan.Suffix.Length > 0 ? 4 : 3;

            if (mappings.Count != expectedMappingCount ||
                headers.Count != 1 ||
                wrappers.Count != 1 ||
                bodies.Count != 1 ||
                suffixes.Count != (structurePlan.Suffix.Length > 0 ? 1 : 0))
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    "Source mappings do not contain exactly the expected preserved and generated regions.",
                    "SourceMappings"));
                return false;
            }

            var header = headers[0];

            if (!header.OriginalStartOffset.HasValue ||
                !header.OriginalLength.HasValue ||
                header.OriginalStartOffset.Value != 0 ||
                header.OriginalLength.Value != structurePlan.Header.Length ||
                header.GeneratedStartOffset != 0 ||
                header.GeneratedLength != structurePlan.Header.Length ||
                !string.Equals(
                    generated.Substring(header.GeneratedStartOffset, header.GeneratedLength),
                    structurePlan.Header,
                    StringComparison.Ordinal) ||
                !string.Equals(
                    script.Substring(
                        header.OriginalStartOffset.Value,
                        header.OriginalLength.Value),
                    structurePlan.Header,
                    StringComparison.Ordinal))
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    "PreservedHeader source mapping does not correspond to the preserved header slice.",
                    "SourceMappings"));
                return false;
            }

            var wrapper = wrappers[0];

            if (wrapper.OriginalStartOffset != null ||
                wrapper.OriginalLength != null ||
                wrapper.GeneratedStartOffset != structurePlan.Header.Length ||
                wrapper.GeneratedLength != assembly.WrapperText.Length ||
                !string.Equals(
                    generated.Substring(wrapper.GeneratedStartOffset, wrapper.GeneratedLength),
                    assembly.WrapperText,
                    StringComparison.Ordinal))
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    "GeneratedWrapper source mapping does not correspond to the generated wrapper slice.",
                    "SourceMappings"));
                return false;
            }

            var body = bodies[0];

            if (!body.OriginalStartOffset.HasValue ||
                !body.OriginalLength.HasValue ||
                body.OriginalStartOffset.Value != structurePlan.BodyStartOffset ||
                body.OriginalLength.Value != structurePlan.BodyLength ||
                body.GeneratedStartOffset != assembly.BodyLiteralStartOffset ||
                body.GeneratedLength != assembly.BodyLiteralLength ||
                !string.Equals(
                    generated.Substring(body.GeneratedStartOffset, body.GeneratedLength),
                    assembly.BodyLiteralExpression,
                    StringComparison.Ordinal) ||
                !string.Equals(
                    script.Substring(
                        body.OriginalStartOffset.Value,
                        body.OriginalLength.Value),
                    structurePlan.Body,
                    StringComparison.Ordinal))
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    "PreservedBodyEmbedded source mapping does not correspond to the original body and generated literal expression.",
                    "SourceMappings"));
                return false;
            }

            if (structurePlan.Suffix.Length > 0)
            {
                var suffix = suffixes[0];

                if (!suffix.OriginalStartOffset.HasValue ||
                    !suffix.OriginalLength.HasValue ||
                    suffix.OriginalStartOffset.Value != structurePlan.SuffixStartOffset ||
                    suffix.OriginalLength.Value != structurePlan.SuffixLength ||
                    suffix.GeneratedStartOffset != assembly.SuffixStartOffset ||
                    suffix.GeneratedLength != structurePlan.Suffix.Length ||
                    !string.Equals(
                        generated.Substring(suffix.GeneratedStartOffset, suffix.GeneratedLength),
                        structurePlan.Suffix,
                        StringComparison.Ordinal) ||
                    !string.Equals(
                        script.Substring(
                            suffix.OriginalStartOffset.Value,
                            suffix.OriginalLength.Value),
                        structurePlan.Suffix,
                        StringComparison.Ordinal))
                {
                    failures.Add(CreateFailure(
                        DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                        "PreservedSuffix source mapping does not correspond to the preserved suffix slice.",
                        "SourceMappings"));
                    return false;
                }
            }

            return true;
        }

        private static void ValidateDeclaration(
            TSqlStatement statement,
            string expectedName,
            DynamicSqlScanResult scan,
            ICollection<DynamicSqlGenerationDiagnostic> failures,
            string constructName)
        {
            if (statement is not DeclareVariableStatement declaration ||
                declaration.Declarations == null ||
                declaration.Declarations.Count != 1)
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    "Each wrapper declaration statement must declare exactly one NVARCHAR(MAX) variable.",
                    constructName));
                return;
            }

            var element = declaration.Declarations[0];

            if (!string.Equals(
                    element.VariableName?.Value,
                    expectedName,
                    StringComparison.Ordinal))
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    $"The wrapper declares '{element.VariableName?.Value ?? "<none>"}' instead of the planned '{expectedName}'.",
                    constructName));
            }

            if (element.DataType is not SqlDataTypeReference sqlType ||
                !IsNVarCharMaxType(sqlType) ||
                element.Value != null)
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    "Generated wrapper variables must be declared as NVARCHAR(MAX) with no initializer.",
                    constructName));
            }

            if (scan.AllDiscoveredNames.Contains(expectedName))
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    $"Generated variable '{expectedName}' collides with a source parameter/variable/identifier name.",
                    constructName));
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
                    "The dynamic SQL assignment is not a max-typed national string literal expression composed only of national literals/NVARCHAR(MAX) casts joined by '+'.",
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

        private static void ValidateParametersAssignment(
            TSqlStatement statement,
            DynamicSqlParameterPlan parameterPlan,
            DynamicSqlAssemblyResult assembly,
            ICollection<DynamicSqlGenerationDiagnostic> failures)
        {
            if (statement is not SetVariableStatement assignment ||
                assignment.CursorDefinition != null ||
                assignment.Expression == null ||
                !string.Equals(
                    assignment.Variable?.Name,
                    parameterPlan.ParametersVariableName,
                    StringComparison.Ordinal))
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    "The parameter-definitions wrapper statement must assign the generated parameter-definitions variable from a constant national literal expression.",
                    "ParameterDefinitionsAssignment"));
                return;
            }

            if (assignment.Expression.StartOffset !=
                    assembly.DefinitionsLiteralStartOffset ||
                assignment.Expression.FragmentLength !=
                    assembly.DefinitionsLiteralLength)
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    "The parameter-definitions assignment expression span does not match the planned embedded definitions literal region.",
                    "ParameterDefinitionsAssignment"));
            }

            if (!TryDecodeNationalLiteralExpression(
                    assignment.Expression,
                    out var decodedDefinitions) ||
                !string.Equals(
                    decodedDefinitions,
                    parameterPlan.DefinitionsText,
                    StringComparison.Ordinal))
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    "Decoded sp_executesql parameter definitions do not equal the planned definitions text byte-for-byte.",
                    "ParameterDefinitionsAssignment"));
                return;
            }

            ValidateDefinitionsText(
                decodedDefinitions,
                parameterPlan,
                failures);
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
                    "The final wrapper statement must be a single sys.sp_executesql EXECUTE statement.",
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
                definitionsArgument.ParameterValue is not VariableReference definitionsReference ||
                string.IsNullOrWhiteSpace(parameterPlan.ParametersVariableName) ||
                !string.Equals(
                    definitionsReference.Name,
                    parameterPlan.ParametersVariableName,
                    StringComparison.Ordinal))
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    "The second sp_executesql argument must be the generated parameter-definitions variable.",
                    "Execution"));
                return;
            }

            if (!ValidateDefinitionsText(
                    parameterPlan.DefinitionsText,
                    parameterPlan,
                    failures))
            {
                return;
            }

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

            if (!DynamicSqlSourceCorrespondence.IsValidSqlVariableName(
                    parameterPlan.SqlVariableName) ||
                scan.AllDiscoveredNames.Contains(parameterPlan.SqlVariableName) ||
                names.Contains(parameterPlan.SqlVariableName))
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    $"Generated dynamic SQL variable name '{parameterPlan.SqlVariableName}' is invalid or collides with a source/parameter name.",
                    "ParameterPlan"));
                return;
            }

            if (parameterPlan.Parameters.Count > 0)
            {
                var parametersVariableName = parameterPlan.ParametersVariableName;

                if (string.IsNullOrWhiteSpace(parametersVariableName) ||
                    !DynamicSqlSourceCorrespondence.IsValidSqlVariableName(
                        parametersVariableName) ||
                    string.Equals(
                        parametersVariableName,
                        parameterPlan.SqlVariableName,
                        StringComparison.OrdinalIgnoreCase) ||
                    scan.AllDiscoveredNames.Contains(parametersVariableName) ||
                    names.Contains(parametersVariableName))
                {
                    failures.Add(CreateFailure(
                        DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                        "Generated parameter-definitions variable name is missing, invalid, or collides with another source/generated name.",
                        "ParameterPlan"));
                    return;
                }
            }
            else if (parameterPlan.ParametersVariableName != null)
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    "Parameter-definitions variable name must not be planned when no parameters are transferred.",
                    "ParameterPlan"));
                return;
            }

            var referenced = new HashSet<string>(
                scan.VariableReferences.Select(r => r.Name),
                StringComparer.OrdinalIgnoreCase);
            var procedureParameterNames = new HashSet<string>(
                scan.ProcedureParameters.Select(p => p.Name),
                StringComparer.OrdinalIgnoreCase);
            var scanParametersByName =
                new Dictionary<string, DynamicSqlProcedureParameterScan>(
                    StringComparer.OrdinalIgnoreCase);

            foreach (var scanned in scan.ProcedureParameters)
            {
                if (!scanParametersByName.ContainsKey(scanned.Name))
                    scanParametersByName[scanned.Name] = scanned;
            }

            var expectedPlanOrder = scan.ProcedureParameters
                .Where(p => referenced.Contains(p.Name))
                .Select(p => p.Name)
                .ToList();

            if (expectedPlanOrder.Count != parameterPlan.Parameters.Count ||
                !expectedPlanOrder.SequenceEqual(
                    parameterPlan.Parameters.Select(p => p.Name),
                    StringComparer.Ordinal))
            {
                failures.Add(CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    "Generated sp_executesql parameter plan is not the referenced procedure parameters in original declaration order.",
                    "ParameterPlan"));
                return;
            }

            foreach (var entry in parameterPlan.Parameters)
            {
                if (!referenced.Contains(entry.Name) ||
                    !procedureParameterNames.Contains(entry.Name) ||
                    !scanParametersByName.TryGetValue(entry.Name, out var scanned))
                {
                    failures.Add(CreateFailure(
                        DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                        $"Planned parameter '{entry.Name}' is not a referenced procedure parameter.",
                        "ParameterPlan"));
                    return;
                }

                if (!string.Equals(
                        scanned.DataTypeText,
                        entry.DataTypeText,
                        StringComparison.Ordinal) ||
                    scanned.IsOutput != entry.IsOutput ||
                    scanned.Length != entry.Length ||
                    scanned.IsMaxLength != entry.IsMaxLength ||
                    scanned.Precision != entry.Precision ||
                    scanned.Scale != entry.Scale)
                {
                    failures.Add(CreateFailure(
                        DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                        $"Planned parameter '{entry.Name}' metadata does not match the validated source procedure parameter declaration.",
                        "ParameterPlan"));
                    return;
                }
            }

            foreach (var name in procedureParameterNames
                         .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                         .ThenBy(n => n, StringComparer.Ordinal))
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

            foreach (var name in referenced
                         .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                         .ThenBy(n => n, StringComparer.Ordinal))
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
            if (TryDecodeMaxTypedNationalLiteralExpression(expression, out decoded))
            {
                return true;
            }

            decoded = string.Empty;
            return false;
        }

        private static bool TryDecodeMaxTypedNationalLiteralExpression(
            ScalarExpression? expression,
            out string decoded)
        {
            if (TryDecode(expression, out var builder, out var isMaxTyped) &&
                isMaxTyped)
            {
                decoded = builder.ToString();
                return true;
            }

            decoded = string.Empty;
            return false;
        }

        private static bool TryDecode(
            ScalarExpression? expression,
            out System.Text.StringBuilder builder,
            out bool isMaxTyped)
        {
            builder = new System.Text.StringBuilder();
            isMaxTyped = false;

            if (expression is StringLiteral literal)
            {
                if (!literal.IsNational || literal.Value == null)
                    return false;

                builder.Append(literal.Value);
                return true;
            }

            if (expression is CastCall castCall &&
                castCall.Parameter is StringLiteral castLiteral &&
                castLiteral.IsNational &&
                castLiteral.Value != null &&
                castCall.DataType is SqlDataTypeReference castType &&
                IsNVarCharMaxType(castType))
            {
                builder.Append(castLiteral.Value);
                isMaxTyped = true;
                return true;
            }

            if (expression is BinaryExpression binary &&
                binary.BinaryExpressionType == BinaryExpressionType.Add &&
                TryDecode(binary.FirstExpression, out var left, out var leftMax) &&
                TryDecode(binary.SecondExpression, out var right, out var rightMax) &&
                (leftMax || rightMax))
            {
                builder.Append(left);
                builder.Append(right);
                isMaxTyped = true;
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
