using GenerateDynamicSql.Models.DynamicSql;
using GenerateDynamicSql.Models.Results.DynamicSql;

namespace GenerateDynamicSql.Generation.DynamicSql
{
    /// <summary>
    /// Centralizes diagnostic creation and enforces the result invariants
    /// (no SQL on non-success, populated error/manual-review views, and
    /// deterministic diagnostic projections).
    /// </summary>
    internal static class DynamicSqlDiagnosticsBuilder
    {
        public static DynamicSqlGenerationDiagnostic CreateRejection(
            string code,
            string message,
            int? sourceOffset = null,
            string? constructName = null,
            string? parameterName = null)
        {
            return new DynamicSqlGenerationDiagnostic
            {
                Code = code,
                Kind = DynamicSqlDiagnosticKind.Validation,
                Severity = DynamicSqlDiagnosticSeverity.Error,
                Message = message,
                SourceOffset = sourceOffset,
                ConstructName = constructName,
                ParameterName = parameterName,
                RequiresManualReview = false
            };
        }

        public static DynamicSqlGenerationDiagnostic CreateManualReview(
            string code,
            string message,
            DynamicSqlDiagnosticKind kind = DynamicSqlDiagnosticKind.ManualReview,
            int? sourceOffset = null,
            int? scopeId = null,
            int? predicateId = null,
            int? fragmentId = null,
            string? constructName = null,
            string? parameterName = null)
        {
            return new DynamicSqlGenerationDiagnostic
            {
                Code = code,
                Kind = kind,
                Severity = DynamicSqlDiagnosticSeverity.Error,
                Message = message,
                SourceOffset = sourceOffset,
                ScopeId = scopeId,
                PredicateId = predicateId,
                FragmentId = fragmentId,
                ConstructName = constructName,
                ParameterName = parameterName,
                RequiresManualReview = true
            };
        }

        public static DynamicSqlGenerationDiagnostic CreateFailure(
            string code,
            string message,
            DynamicSqlDiagnosticKind kind = DynamicSqlDiagnosticKind.Internal,
            string? constructName = null,
            int? sourceOffset = null)
        {
            return new DynamicSqlGenerationDiagnostic
            {
                Code = code,
                Kind = kind,
                Severity = DynamicSqlDiagnosticSeverity.Error,
                Message = message,
                SourceOffset = sourceOffset,
                ConstructName = constructName,
                RequiresManualReview = false
            };
        }

        public static DynamicSqlGenerationDiagnostic CreateWarning(
            string code,
            string message,
            DynamicSqlDiagnosticKind kind = DynamicSqlDiagnosticKind.Eligibility,
            int? sourceOffset = null,
            int? scopeId = null,
            int? predicateId = null,
            int? fragmentId = null,
            string? constructName = null,
            string? parameterName = null)
        {
            return new DynamicSqlGenerationDiagnostic
            {
                Code = code,
                Kind = kind,
                Severity = DynamicSqlDiagnosticSeverity.Warning,
                Message = message,
                SourceOffset = sourceOffset,
                ScopeId = scopeId,
                PredicateId = predicateId,
                FragmentId = fragmentId,
                ConstructName = constructName,
                ParameterName = parameterName,
                RequiresManualReview = false
            };
        }

        public static DynamicSqlGenerationDiagnostic CreateInformation(
            string code,
            string message,
            int? sourceOffset = null,
            string? constructName = null)
        {
            return new DynamicSqlGenerationDiagnostic
            {
                Code = code,
                Kind = DynamicSqlDiagnosticKind.Eligibility,
                Severity = DynamicSqlDiagnosticSeverity.Information,
                Message = message,
                SourceOffset = sourceOffset,
                ConstructName = constructName,
                RequiresManualReview = false
            };
        }

        public static DynamicSqlGenerationResult BuildResult(
            DynamicSqlGenerationStatus status,
            DynamicSqlGenerationEligibility eligibility,
            string? generatedSql,
            IReadOnlyList<DynamicSqlGeneratedParameterInfo>? parameters,
            IReadOnlyList<DynamicSqlGenerationDiagnostic> diagnostics,
            IReadOnlyList<DynamicSqlSourceMapping>? sourceMappings)
        {
            var success =
                status is DynamicSqlGenerationStatus.Succeeded or
                    DynamicSqlGenerationStatus.SucceededWithWarnings;

            if (success && string.IsNullOrEmpty(generatedSql))
            {
                throw new InvalidOperationException(
                    "A successful generation result must contain generated SQL.");
            }

            if (!success && generatedSql != null)
            {
                throw new InvalidOperationException(
                    "Generated SQL must be null for non-success statuses.");
            }

            var manualReview = diagnostics
                .Where(d => d.RequiresManualReview)
                .Select(d => d.Message)
                .ToList();

            var errors = diagnostics
                .Where(d =>
                    d.Severity == DynamicSqlDiagnosticSeverity.Error &&
                    !d.RequiresManualReview)
                .Select(d => d.Message)
                .ToList();

            if (status is DynamicSqlGenerationStatus.Rejected or
                    DynamicSqlGenerationStatus.Failed &&
                errors.Count == 0)
            {
                errors.Add(
                    status == DynamicSqlGenerationStatus.Rejected
                        ? "The generation request was rejected."
                        : "Dynamic SQL generation failed.");
            }

            var warnings = diagnostics
                .Where(d => d.Severity == DynamicSqlDiagnosticSeverity.Warning)
                .Select(d => d.Message)
                .ToList();

            return new DynamicSqlGenerationResult
            {
                Status = status,
                Eligibility = eligibility,
                GeneratedSql = success ? generatedSql : null,
                Parameters = success && parameters != null
                    ? parameters
                    : Array.Empty<DynamicSqlGeneratedParameterInfo>(),
                Diagnostics = diagnostics,
                SourceMappings = success && sourceMappings != null
                    ? sourceMappings
                    : Array.Empty<DynamicSqlSourceMapping>(),
                Errors = errors,
                Warnings = warnings,
                ManualReviewItems = manualReview
            };
        }

        public static DynamicSqlGenerationEligibility Classify(
            IReadOnlyCollection<DynamicSqlGenerationDiagnostic> diagnostics)
        {
            if (diagnostics.Any(d =>
                    d.Severity == DynamicSqlDiagnosticSeverity.Error &&
                    !d.RequiresManualReview))
            {
                return DynamicSqlGenerationEligibility.Rejected;
            }

            if (diagnostics.Any(d => d.RequiresManualReview))
                return DynamicSqlGenerationEligibility.RequiresManualReview;

            if (diagnostics.Any(d =>
                    d.Severity == DynamicSqlDiagnosticSeverity.Warning))
            {
                return DynamicSqlGenerationEligibility.ReadyWithWarnings;
            }

            return DynamicSqlGenerationEligibility.Ready;
        }
    }
}
