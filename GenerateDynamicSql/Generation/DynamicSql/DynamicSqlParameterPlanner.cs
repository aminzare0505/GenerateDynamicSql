using System.Globalization;
using System.Text;
using GenerateDynamicSql.Models.DynamicSql;
using GenerateDynamicSql.Models.Join;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace GenerateDynamicSql.Generation.DynamicSql
{
    internal sealed class DynamicSqlParameterPlanEntry
    {
        public required string Name { get; init; }

        public required string DataTypeText { get; init; }

        public int? Length { get; init; }

        public bool IsMaxLength { get; init; }

        public int? Precision { get; init; }

        public int? Scale { get; init; }

        public required bool IsOutput { get; init; }

        public required int DeclarationOrder { get; init; }

        public DynamicSqlGeneratedParameterInfo ToInfo()
        {
            return new DynamicSqlGeneratedParameterInfo
            {
                Name = Name,
                SourceKind = SqlParameterKind.ProcedureParameter,
                DataType = DataTypeText,
                Length = Length,
                IsMaxLength = IsMaxLength,
                Precision = Precision,
                Scale = Scale,
                IsOutput = IsOutput,
                IsDeclared = true,
                IsBound = true
            };
        }
    }

    internal sealed class DynamicSqlParameterPlan
    {
        public required string SqlVariableName { get; init; }

        public string? ParametersVariableName { get; init; }

        public required IReadOnlyList<DynamicSqlParameterPlanEntry> Parameters { get; init; }

        public required string DefinitionsText { get; init; }

        public required string BindingsText { get; init; }

        public required IReadOnlyList<DynamicSqlGeneratedParameterInfo> ParameterInfos { get; init; }
    }

    /// <summary>
    /// Plans the scalar procedure-parameter transfer across the
    /// <c>sys.sp_executesql</c> boundary. Only parameters actually referenced
    /// by the complete body are declared and bound, in original declaration
    /// order, with preserved names/types/OUTPUT. Runtime values are never
    /// inspected or concatenated; locals, table variables, and cursors remain
    /// wholly inside the batch.
    /// </summary>
    internal sealed class DynamicSqlParameterPlanner
    {
        private const int MaxNameAttempts = 1000;

        public DynamicSqlParameterPlan? Plan(
            DynamicSqlGenerationRequest request,
            DynamicSqlStructurePlan structurePlan,
            DynamicSqlScanResult scan,
            ICollection<DynamicSqlGenerationDiagnostic> diagnostics)
        {
            var referencedNames = new HashSet<string>(
                scan.VariableReferences.Select(r => r.Name),
                StringComparer.OrdinalIgnoreCase);

            var declaredInBatch = new HashSet<string>(
                scan.ProcedureParameters.Select(p => p.Name),
                StringComparer.OrdinalIgnoreCase);

            foreach (var declaration in scan.BodyDeclarations)
                declaredInBatch.Add(declaration.Name);

            foreach (var referenced in scan.VariableReferences)
            {
                if (declaredInBatch.Contains(referenced.Name))
                    continue;

                var alreadyReported = diagnostics.Any(d =>
                    d.Code == DynamicSqlDiagnosticCodes.UnresolvedVariable &&
                    string.Equals(
                        d.ParameterName,
                        referenced.Name,
                        StringComparison.OrdinalIgnoreCase));

                if (alreadyReported)
                    return null;

                diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateManualReview(
                    DynamicSqlDiagnosticCodes.ParameterClosure,
                    $"Parameter closure failed: variable '{referenced.Name}' referenced inside the dynamic batch is neither a declared procedure parameter nor declared inside the body.",
                    kind: DynamicSqlDiagnosticKind.ParameterSafety,
                    sourceOffset: referenced.StartOffset,
                    constructName: "VariableReference",
                    parameterName: referenced.Name));
                return null;
            }

            var entries = new List<DynamicSqlParameterPlanEntry>();
            var order = 0;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var parameterSource in scan.ProcedureParameters)
            {
                order++;

                if (!seen.Add(parameterSource.Name))
                {
                    diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateManualReview(
                        DynamicSqlDiagnosticCodes.ParameterClosure,
                        $"Procedure parameter '{parameterSource.Name}' is declared more than once; closure cannot be proven.",
                        kind: DynamicSqlDiagnosticKind.ParameterSafety,
                        constructName: "ProcedureParameter",
                        parameterName: parameterSource.Name));
                    return null;
                }

                if (!referencedNames.Contains(parameterSource.Name))
                    continue;

                if (!parameterSource.IsSupportedScalar)
                {
                    diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateManualReview(
                        DynamicSqlDiagnosticCodes.UnsupportedParameterType,
                        $"Procedure parameter '{parameterSource.Name}' cannot be transferred as a scalar sp_executesql parameter: {parameterSource.UnsupportedReason ?? "unsupported type"}.",
                        kind: DynamicSqlDiagnosticKind.ParameterSafety,
                        constructName: "ProcedureParameter",
                        parameterName: parameterSource.Name));
                    return null;
                }

                if (string.IsNullOrWhiteSpace(parameterSource.DataTypeText) ||
                    !ValidateTypeText(parameterSource, out var canonicalTypeText))
                {
                    diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateManualReview(
                        DynamicSqlDiagnosticCodes.ParameterClosure,
                        $"Procedure parameter '{parameterSource.Name}' has type metadata '{parameterSource.DataTypeText}' that could not be validated as a supported scalar declaration snippet.",
                        kind: DynamicSqlDiagnosticKind.ParameterSafety,
                        constructName: "ProcedureParameter",
                        parameterName: parameterSource.Name));
                    return null;
                }

                entries.Add(new DynamicSqlParameterPlanEntry
                {
                    Name = parameterSource.Name,
                    DataTypeText = canonicalTypeText,
                    Length = parameterSource.Length,
                    IsMaxLength = parameterSource.IsMaxLength,
                    Precision = parameterSource.Precision,
                    Scale = parameterSource.Scale,
                    IsOutput = parameterSource.IsOutput,
                    DeclarationOrder = order
                });
            }

            var reservedGeneratedNames = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);
            var sqlVariableName = AllocateGeneratedVariableName(
                request.Options.GeneratedVariablePrefix,
                "Sql",
                scan,
                reservedGeneratedNames,
                diagnostics);

            if (sqlVariableName == null)
                return null;

            string? parametersVariableName = null;

            if (entries.Count > 0)
            {
                parametersVariableName = AllocateGeneratedVariableName(
                    request.Options.GeneratedVariablePrefix,
                    "Params",
                    scan,
                    reservedGeneratedNames,
                    diagnostics);

                if (parametersVariableName == null)
                    return null;
            }

            var definitionsText = BuildDefinitions(entries, diagnostics);

            if (definitionsText == null)
                return null;

            if (entries.Count > 0 &&
                !ValidateDefinitionsSnippet(definitionsText, entries, diagnostics))
            {
                return null;
            }

            var bindingsText = BuildBindings(entries);

            return new DynamicSqlParameterPlan
            {
                SqlVariableName = sqlVariableName,
                ParametersVariableName = parametersVariableName,
                Parameters = entries,
                DefinitionsText = definitionsText,
                BindingsText = bindingsText,
                ParameterInfos = entries.Select(e => e.ToInfo()).ToList()
            };
        }

        private static bool ValidateTypeText(
            DynamicSqlProcedureParameterScan parameter,
            out string canonicalTypeText)
        {
            canonicalTypeText = parameter.DataTypeText;

            if (!DynamicSqlSourceCorrespondence.TryParseProcedureTypeSnippet(
                    parameter.DataTypeText,
                    out var parsedType,
                    out _) ||
                parsedType == null)
            {
                return false;
            }

            canonicalTypeText =
                DynamicSqlSourceCorrespondence.GenerateFragmentText(parsedType);

            return string.Equals(
                canonicalTypeText,
                parameter.DataTypeText,
                StringComparison.Ordinal);
        }

        private static string? AllocateGeneratedVariableName(
            string prefix,
            string roleSuffix,
            DynamicSqlScanResult scan,
            ISet<string> reservedNames,
            ICollection<DynamicSqlGenerationDiagnostic> diagnostics)
        {
            for (var attempt = 0; attempt <= MaxNameAttempts; attempt++)
            {
                var candidate = attempt == 0
                    ? prefix + roleSuffix
                    : prefix + roleSuffix + attempt.ToString(CultureInfo.InvariantCulture);

                if (!DynamicSqlSourceCorrespondence.IsValidSqlVariableName(candidate))
                    continue;

                if (scan.AllDiscoveredNames.Contains(candidate) ||
                    reservedNames.Contains(candidate))
                {
                    continue;
                }

                reservedNames.Add(candidate);
                return candidate;
            }

            diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateManualReview(
                DynamicSqlDiagnosticCodes.GeneratedNameCollision,
                $"Unable to allocate a collision-free generated dynamic SQL variable name using prefix '{prefix}'.",
                kind: DynamicSqlDiagnosticKind.ParameterSafety,
                constructName: "GeneratedVariableName",
                parameterName: roleSuffix));
            return null;
        }

        private static string? BuildDefinitions(
            IReadOnlyList<DynamicSqlParameterPlanEntry> entries,
            ICollection<DynamicSqlGenerationDiagnostic> diagnostics)
        {
            if (entries.Count == 0)
                return string.Empty;

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var entry in entries)
            {
                if (!DynamicSqlSourceCorrespondence.IsValidSqlVariableName(entry.Name))
                {
                    diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateManualReview(
                        DynamicSqlDiagnosticCodes.ParameterClosure,
                        $"Procedure parameter name '{entry.Name}' is not a valid SQL variable name.",
                        kind: DynamicSqlDiagnosticKind.ParameterSafety,
                        constructName: "ProcedureParameter",
                        parameterName: entry.Name));
                    return null;
                }

                if (!seen.Add(entry.Name))
                {
                    diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateManualReview(
                        DynamicSqlDiagnosticCodes.ParameterClosure,
                        $"Procedure parameter '{entry.Name}' is duplicated in the sp_executesql definition list.",
                        kind: DynamicSqlDiagnosticKind.ParameterSafety,
                        constructName: "ProcedureParameter",
                        parameterName: entry.Name));
                    return null;
                }
            }

            var builder = new StringBuilder();

            for (var i = 0; i < entries.Count; i++)
            {
                if (i > 0)
                    builder.Append(", ");

                var entry = entries[i];
                builder.Append(entry.Name);
                builder.Append(' ');
                builder.Append(entry.DataTypeText);

                if (entry.IsOutput)
                    builder.Append(" OUTPUT");
            }

            return builder.ToString();
        }

        private static bool ValidateDefinitionsSnippet(
            string definitionsText,
            IReadOnlyList<DynamicSqlParameterPlanEntry> entries,
            ICollection<DynamicSqlGenerationDiagnostic> diagnostics)
        {
            if (!DynamicSqlSourceCorrespondence.TryParseProcedureSnippet(
                    definitionsText,
                    out var parsedProcedure,
                    out var parseErrors) ||
                parsedProcedure == null)
            {
                diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateManualReview(
                    DynamicSqlDiagnosticCodes.ParameterClosure,
                    "The generated sp_executesql parameter definition list could not be re-parsed: " +
                    DynamicSqlSourceCorrespondence.FormatParseErrors(parseErrors),
                    kind: DynamicSqlDiagnosticKind.ParameterSafety,
                    constructName: "ParameterDefinitions"));
                return false;
            }

            var parsedParameters = parsedProcedure.Parameters;

            if (parsedParameters.Count != entries.Count)
            {
                diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateManualReview(
                    DynamicSqlDiagnosticCodes.ParameterClosure,
                    $"The generated sp_executesql definition list parsed to {parsedParameters.Count} parameter(s) instead of the planned {entries.Count}.",
                    kind: DynamicSqlDiagnosticKind.ParameterSafety,
                    constructName: "ParameterDefinitions"));
                return false;
            }

            for (var i = 0; i < entries.Count; i++)
            {
                var expected = entries[i];
                var actual = parsedParameters[i];
                var actualName = actual.VariableName?.Value;
                var actualTypeText = actual.DataType == null
                    ? string.Empty
                    : DynamicSqlSourceCorrespondence.GenerateFragmentText(actual.DataType);
                var actualIsOutput = actual.Modifier == ParameterModifier.Output;

                if (!string.Equals(actualName, expected.Name, StringComparison.Ordinal) ||
                    !string.Equals(actualTypeText, expected.DataTypeText, StringComparison.Ordinal) ||
                    actualIsOutput != expected.IsOutput ||
                    actual.IsVarying ||
                    actual.Nullable != null ||
                    actual.Value != null)
                {
                    diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateManualReview(
                        DynamicSqlDiagnosticCodes.ParameterClosure,
                        $"The generated sp_executesql definition for parameter '{expected.Name}' does not re-parse to the planned name/type/OUTPUT metadata.",
                        kind: DynamicSqlDiagnosticKind.ParameterSafety,
                        constructName: "ParameterDefinitions",
                        parameterName: expected.Name));
                    return false;
                }
            }

            return true;
        }

        private static string BuildBindings(
            IReadOnlyList<DynamicSqlParameterPlanEntry> entries)
        {
            var builder = new StringBuilder();

            for (var i = 0; i < entries.Count; i++)
            {
                if (i > 0)
                    builder.Append(", ");

                var entry = entries[i];
                builder.Append(entry.Name);
                builder.Append(" = ");
                builder.Append(entry.Name);

                if (entry.IsOutput)
                    builder.Append(" OUTPUT");
            }

            return builder.ToString();
        }
    }
}
