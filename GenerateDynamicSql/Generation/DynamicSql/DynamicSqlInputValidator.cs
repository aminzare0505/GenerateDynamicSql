using GenerateDynamicSql.Models.DynamicSql;

namespace GenerateDynamicSql.Generation.DynamicSql
{
    /// <summary>
    /// Validates the structural request contract, body bounds, options, and
    /// optional source hash before parsing or eligibility evaluation.
    /// </summary>
    internal sealed class DynamicSqlInputValidator
    {
        public IReadOnlyList<DynamicSqlGenerationDiagnostic> Validate(
            DynamicSqlGenerationRequest request)
        {
            var diagnostics = new List<DynamicSqlGenerationDiagnostic>();

            if (request.OriginalScript == null)
            {
                AddRejected(
                    diagnostics,
                    DynamicSqlDiagnosticCodes.InputInvalid,
                    "OriginalScript is required.");
            }
            else if (string.IsNullOrWhiteSpace(request.OriginalScript))
            {
                AddRejected(
                    diagnostics,
                    DynamicSqlDiagnosticCodes.InputInvalid,
                    "OriginalScript must not be empty or whitespace.");
            }

            if (request.Analysis == null)
            {
                AddRejected(
                    diagnostics,
                    DynamicSqlDiagnosticCodes.AnalysisModelInvalid,
                    "Analysis is required.");
            }

            if (request.Procedure == null)
            {
                AddRejected(
                    diagnostics,
                    DynamicSqlDiagnosticCodes.ProcedureMetadataInvalid,
                    "Procedure metadata is required.");
            }

            if (request.Options == null)
            {
                AddRejected(
                    diagnostics,
                    DynamicSqlDiagnosticCodes.InputInvalid,
                    "Generation options are required.");
            }

            if (request.Procedure != null)
            {
                ValidateProcedureInfo(request, diagnostics);
            }

            if (request.Options != null)
            {
                ValidateOptions(request.Options, diagnostics);
            }

            return diagnostics;
        }

        private static void ValidateProcedureInfo(
            DynamicSqlGenerationRequest request,
            ICollection<DynamicSqlGenerationDiagnostic> diagnostics)
        {
            var procedure = request.Procedure;

            if (string.IsNullOrWhiteSpace(procedure.ProcedureName))
            {
                AddRejected(
                    diagnostics,
                    DynamicSqlDiagnosticCodes.ProcedureMetadataInvalid,
                    "ProcedureName is required.");
            }

            if (procedure.SchemaName != null &&
                procedure.SchemaName.Length == 0)
            {
                AddRejected(
                    diagnostics,
                    DynamicSqlDiagnosticCodes.ProcedureMetadataInvalid,
                    "SchemaName must not be empty when supplied.");
            }

            if (procedure.BodyStartOffset < 0)
            {
                AddRejected(
                    diagnostics,
                    DynamicSqlDiagnosticCodes.ProcedureMetadataInvalid,
                    "BodyStartOffset must be non-negative.");
            }

            if (procedure.BodyLength <= 0)
            {
                AddRejected(
                    diagnostics,
                    DynamicSqlDiagnosticCodes.ProcedureMetadataInvalid,
                    "BodyLength must be positive.");
            }

            if (request.OriginalScript != null)
            {
                var scriptLength = request.OriginalScript.Length;

                if (procedure.BodyStartOffset < 0 ||
                    procedure.BodyLength <= 0 ||
                    procedure.BodyStartOffset > scriptLength ||
                    procedure.BodyLength > scriptLength - procedure.BodyStartOffset)
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.ProcedureMetadataInvalid,
                        "Body span lies outside OriginalScript.");
                }
            }

            if (procedure.ExpectedSourceHash != null)
            {
                var expected = procedure.ExpectedSourceHash.Trim();

                if (!IsSha256Hex(expected))
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.SourceHashMismatch,
                        "ExpectedSourceHash must be a 64-character SHA-256 hexadecimal value.");
                }
                else if (request.OriginalScript != null)
                {
                    var actual =
                        DynamicSqlSourceCorrespondence.ComputeSha256Hex(
                            request.OriginalScript);

                    if (!string.Equals(
                            expected,
                            actual,
                            StringComparison.OrdinalIgnoreCase))
                    {
                        AddRejected(
                            diagnostics,
                            DynamicSqlDiagnosticCodes.SourceHashMismatch,
                            "ExpectedSourceHash does not match OriginalScript.");
                    }
                }
            }
        }

        private static void ValidateOptions(
            DynamicSqlGenerationOptions options,
            ICollection<DynamicSqlGenerationDiagnostic> diagnostics)
        {
            if (options.Mode != DynamicSqlGenerationMode.PreserveSemantics)
            {
                AddRejected(
                    diagnostics,
                    DynamicSqlDiagnosticCodes.UnsupportedOption,
                    $"Generation mode '{options.Mode}' is not implemented. Only PreserveSemantics Mode A is supported.",
                    constructName: nameof(options.Mode));
            }

            if (options.SelectedOptionalPredicateIds == null)
            {
                AddRejected(
                    diagnostics,
                    DynamicSqlDiagnosticCodes.InputInvalid,
                    "SelectedOptionalPredicateIds must not be null.");
            }
            else if (options.SelectedOptionalPredicateIds.Count > 0)
            {
                AddRejected(
                    diagnostics,
                    DynamicSqlDiagnosticCodes.UnsupportedOption,
                    "Mode B optional predicate selection is not implemented; SelectedOptionalPredicateIds must be empty.",
                    constructName: nameof(options.SelectedOptionalPredicateIds));
            }

            if (!DynamicSqlSourceCorrespondence.IsValidVariablePrefix(
                    options.GeneratedVariablePrefix))
            {
                AddRejected(
                    diagnostics,
                    DynamicSqlDiagnosticCodes.UnsupportedOption,
                    "GeneratedVariablePrefix must start with '@' followed by a non-'@' identifier fragment and contain only identifier characters.",
                    constructName: nameof(options.GeneratedVariablePrefix));
            }
            else if (options.GeneratedVariablePrefix.Length > 120)
            {
                AddRejected(
                    diagnostics,
                    DynamicSqlDiagnosticCodes.UnsupportedOption,
                    "GeneratedVariablePrefix is too long to form a valid SQL variable name.",
                    constructName: nameof(options.GeneratedVariablePrefix));
            }
        }

        private static bool IsSha256Hex(string value)
        {
            if (value.Length != 64)
                return false;

            foreach (var c in value)
            {
                if (!Uri.IsHexDigit(c))
                    return false;
            }

            return true;
        }

        private static void AddRejected(
            ICollection<DynamicSqlGenerationDiagnostic> diagnostics,
            string code,
            string message,
            string? constructName = null)
        {
            diagnostics.Add(new DynamicSqlGenerationDiagnostic
            {
                Code = code,
                Kind = DynamicSqlDiagnosticKind.Validation,
                Severity = DynamicSqlDiagnosticSeverity.Error,
                Message = message,
                ConstructName = constructName,
                RequiresManualReview = false
            });
        }
    }
}
