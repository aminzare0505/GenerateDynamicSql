using GenerateDynamicSql.Models.DynamicSql;
using GenerateDynamicSql.Models.Join;

namespace GenerateDynamicSql.Generation.DynamicSql
{
    internal sealed class DynamicSqlStructurePlan
    {
        public required string OriginalScript { get; init; }

        public required string Header { get; init; }

        public required string Body { get; init; }

        public required string Suffix { get; init; }

        public required int HeaderLength { get; init; }

        public required int BodyStartOffset { get; init; }

        public required int BodyLength { get; init; }

        public required int SuffixStartOffset { get; init; }

        public required int SuffixLength { get; init; }

        public required bool WholeBodyPreserved { get; init; }
    }

    internal sealed class DynamicSqlFragmentSelection
    {
        public required bool AllFragmentsPreserved { get; init; }

        public required IReadOnlyList<int> PreservedFragmentIds { get; init; }

        public required IReadOnlyList<int> PreservedPredicateIds { get; init; }

        public required IReadOnlyList<int> PreservedScopeIds { get; init; }

        public required IReadOnlyList<int> SelectedOptionalPredicateIds { get; init; }
    }

    internal sealed class DynamicSqlStructurePlanner
    {
        public DynamicSqlStructurePlan? Plan(
            DynamicSqlGenerationRequest request,
            DynamicSqlSourceInfo source,
            ICollection<DynamicSqlGenerationDiagnostic> diagnostics)
        {
            if (!source.BodySpanMatchesCompleteBody)
            {
                diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateManualReview(
                    DynamicSqlDiagnosticCodes.StatementOutsideBody,
                    "The supplied body span is not the complete procedure body; whole-body planning cannot continue.",
                    constructName: "BodySpan"));
                return null;
            }

            var script = request.OriginalScript;

            if (string.IsNullOrEmpty(source.Body) ||
                source.FullBodyStartOffset < 0 ||
                source.FullBodyLength <= 0 ||
                source.FullBodyStartOffset + source.FullBodyLength > script.Length)
            {
                diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    "The complete procedure body span is invalid for structure planning.",
                    DynamicSqlDiagnosticKind.Assembly,
                    constructName: "BodySpan"));
                return null;
            }

            var expectedHeader = script[..source.FullBodyStartOffset];
            var expectedBody = script.Substring(
                source.FullBodyStartOffset,
                source.FullBodyLength);
            var expectedSuffix = script[(source.FullBodyStartOffset + source.FullBodyLength)..];

            if (!string.Equals(expectedHeader, source.Header, StringComparison.Ordinal) ||
                !string.Equals(expectedBody, source.Body, StringComparison.Ordinal) ||
                !string.Equals(expectedSuffix, source.Suffix, StringComparison.Ordinal))
            {
                diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateFailure(
                    DynamicSqlDiagnosticCodes.OutputStructuralFailure,
                    "Source-correspondence slices do not reproduce OriginalScript exactly.",
                    DynamicSqlDiagnosticKind.Assembly,
                    constructName: "SourceSlices"));
                return null;
            }

            return new DynamicSqlStructurePlan
            {
                OriginalScript = script,
                Header = source.Header,
                Body = source.Body,
                Suffix = source.Suffix,
                HeaderLength = source.Header.Length,
                BodyStartOffset = source.FullBodyStartOffset,
                BodyLength = source.Body.Length,
                SuffixStartOffset = source.FullBodyStartOffset + source.Body.Length,
                SuffixLength = source.Suffix.Length,
                WholeBodyPreserved = true
            };
        }
    }

    internal sealed class DynamicSqlFragmentSelector
    {
        public DynamicSqlFragmentSelection? Select(
            DynamicSqlGenerationRequest request,
            DynamicSqlStructurePlan structurePlan,
            ICollection<DynamicSqlGenerationDiagnostic> diagnostics)
        {
            if (request.Options.Mode != DynamicSqlGenerationMode.PreserveSemantics)
            {
                diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateRejection(
                    DynamicSqlDiagnosticCodes.UnsupportedOption,
                    $"Generation mode '{request.Options.Mode}' is not implemented.",
                    constructName: nameof(request.Options.Mode)));
                return null;
            }

            if (request.Options.SelectedOptionalPredicateIds.Count > 0)
            {
                diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateRejection(
                    DynamicSqlDiagnosticCodes.UnsupportedOption,
                    "Mode B optional predicate selection is not implemented; Mode A preserves the whole body.",
                    constructName: nameof(request.Options.SelectedOptionalPredicateIds)));
                return null;
            }

            if (!structurePlan.WholeBodyPreserved)
            {
                diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateManualReview(
                    DynamicSqlDiagnosticCodes.StatementOutsideBody,
                    "Mode A requires whole-body preservation; partial-body preservation is not implemented."));
                return null;
            }

            var analysis = request.Analysis;

            return new DynamicSqlFragmentSelection
            {
                AllFragmentsPreserved = true,
                PreservedFragmentIds = analysis.Fragments
                    .Where(f => f != null)
                    .Select(f => f.FragmentId)
                    .ToList(),
                PreservedPredicateIds = analysis.Predicates
                    .Where(p => p != null)
                    .Select(p => p.PredicateId)
                    .ToList(),
                PreservedScopeIds = analysis.QueryScopes
                    .Where(s => s != null)
                    .Select(s => s.ScopeId)
                    .ToList(),
                SelectedOptionalPredicateIds = Array.Empty<int>()
            };
        }
    }
}
