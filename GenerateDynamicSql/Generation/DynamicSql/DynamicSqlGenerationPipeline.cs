using GenerateDynamicSql.Models.DynamicSql;
using GenerateDynamicSql.Models.Results.DynamicSql;

namespace GenerateDynamicSql.Generation.DynamicSql
{
    /// <summary>
    /// Preservation-only (Mode A) Dynamic SQL generation pipeline. The
    /// pipeline validates the request, source, and Analysis Model; runs a
    /// full-source AST scope-sensitivity and closure scan; evaluates
    /// eligibility gates; plans parameter transfer; assembles a deterministic
    /// <c>sys.sp_executesql</c> wrapper; and validates the final output before
    /// returning it. No SQL is executed and no database is accessed.
    /// </summary>
    /// <remarks>
    /// The pipeline is stateless across calls and never mutates the caller's
    /// <see cref="DynamicSqlGenerationRequest"/> or its Analysis Model
    /// snapshot. Expected validation or eligibility failures are returned as
    /// <see cref="DynamicSqlGenerationResult"/> values with no generated SQL;
    /// unexpected internal failures are converted to
    /// <see cref="DynamicSqlGenerationStatus.Failed"/> results.
    /// </remarks>
    public sealed class DynamicSqlGenerationPipeline
    {
        private readonly DynamicSqlInputValidator _inputValidator = new();
        private readonly DynamicSqlEligibilityEvaluator _eligibilityEvaluator = new();
        private readonly DynamicSqlStructurePlanner _structurePlanner = new();
        private readonly DynamicSqlFragmentSelector _fragmentSelector = new();
        private readonly DynamicSqlScopeSensitivityScanner _scanner = new();
        private readonly DynamicSqlParameterPlanner _parameterPlanner = new();
        private readonly DynamicSqlAssembler _assembler = new();
        private readonly DynamicSqlOutputValidator _outputValidator = new();

        /// <summary>
        /// Runs the Dynamic SQL generation pipeline for one validated
        /// complete-procedure request.
        /// </summary>
        /// <param name="request">
        /// The generation request containing the original procedure script,
        /// the existing Analysis Model snapshot, procedure metadata, and
        /// generation options.
        /// </param>
        /// <returns>
        /// A deterministic result containing generated SQL only for
        /// <see cref="DynamicSqlGenerationStatus.Succeeded"/> or
        /// <see cref="DynamicSqlGenerationStatus.SucceededWithWarnings"/>.
        /// </returns>
        /// <exception cref="ArgumentNullException">
        /// Thrown when <paramref name="request"/> is <see langword="null"/>.
        /// </exception>
        public DynamicSqlGenerationResult Generate(
            DynamicSqlGenerationRequest request)
        {
            if (request == null)
                throw new ArgumentNullException(nameof(request));

            var diagnostics = new List<DynamicSqlGenerationDiagnostic>();

            try
            {
                // Stage 1: request/options validation.
                diagnostics.AddRange(_inputValidator.Validate(request));

                if (HasRejection(diagnostics))
                    return BuildRejected(diagnostics);

                // Stage 2: source parsing and source/model correspondence
                // setup.
                var sourceDiagnostics = new List<DynamicSqlGenerationDiagnostic>();
                var sourceInfo = DynamicSqlSourceAnalyzer.Analyze(
                    request,
                    sourceDiagnostics);
                diagnostics.AddRange(sourceDiagnostics);

                if (sourceInfo == null || HasRejection(diagnostics))
                    return BuildRejected(diagnostics);

                // Stage 3: Analysis Model integrity and correspondence
                // validation (read-only).
                var analysisDiagnostics = new DynamicSqlAnalysisValidator()
                    .Validate(request, sourceInfo);
                diagnostics.AddRange(analysisDiagnostics);

                if (HasRejection(diagnostics))
                    return BuildRejected(diagnostics);

                // Stage 4: full-source AST scope-sensitivity and closure scan.
                var scan = _scanner.Scan(sourceInfo);
                diagnostics.AddRange(scan.Diagnostics);

                // Stage 5: eligibility evaluation (Section 8A gates, model
                // statuses, module SET metadata, permission precondition).
                var eligibility = _eligibilityEvaluator.Evaluate(
                    request,
                    scan,
                    diagnostics);

                if (eligibility == DynamicSqlGenerationEligibility.Rejected)
                    return BuildRejected(diagnostics);

                if (eligibility ==
                    DynamicSqlGenerationEligibility.RequiresManualReview)
                {
                    return BuildManualReview(diagnostics);
                }

                // Stage 6: immutable whole-body structure planning and
                // fragment selection.
                var structureDiagnostics =
                    new List<DynamicSqlGenerationDiagnostic>();
                var structurePlan = _structurePlanner.Plan(
                    request,
                    sourceInfo,
                    structureDiagnostics);
                diagnostics.AddRange(structureDiagnostics);

                if (structurePlan == null)
                {
                    return BuildStageNonSuccess(
                        diagnostics,
                        eligibility);
                }

                var selectionDiagnostics =
                    new List<DynamicSqlGenerationDiagnostic>();
                var selection = _fragmentSelector.Select(
                    request,
                    structurePlan,
                    selectionDiagnostics);
                diagnostics.AddRange(selectionDiagnostics);

                if (selection == null)
                {
                    return BuildStageNonSuccess(
                        diagnostics,
                        eligibility);
                }

                // Stage 7: parameter planning.
                var parameterDiagnostics =
                    new List<DynamicSqlGenerationDiagnostic>();
                var parameterPlan = _parameterPlanner.Plan(
                    request,
                    structurePlan,
                    scan,
                    parameterDiagnostics);
                diagnostics.AddRange(parameterDiagnostics);

                if (parameterPlan == null)
                {
                    return BuildStageNonSuccess(
                        diagnostics,
                        eligibility);
                }

                // Stage 8: deterministic wrapper assembly.
                var assembly = _assembler.Assemble(
                    structurePlan,
                    parameterPlan,
                    request.Options);

                // Stage 9: output parse/structural validation and inner SQL
                // re-scan. No SQL is returned unless validation succeeds.
                var validationDiagnostics =
                    new List<DynamicSqlGenerationDiagnostic>();
                var valid = _outputValidator.Validate(
                    request,
                    structurePlan,
                    parameterPlan,
                    scan,
                    assembly,
                    validationDiagnostics);
                diagnostics.AddRange(validationDiagnostics);

                if (!valid)
                {
                    return DynamicSqlDiagnosticsBuilder.BuildResult(
                        DynamicSqlGenerationStatus.Failed,
                        eligibility,
                        generatedSql: null,
                        parameters: null,
                        diagnostics,
                        sourceMappings: null);
                }

                var successStatus =
                    eligibility == DynamicSqlGenerationEligibility.ReadyWithWarnings
                        ? DynamicSqlGenerationStatus.SucceededWithWarnings
                        : DynamicSqlGenerationStatus.Succeeded;

                return DynamicSqlDiagnosticsBuilder.BuildResult(
                    successStatus,
                    eligibility,
                    assembly.GeneratedSql,
                    parameterPlan.ParameterInfos,
                    diagnostics,
                    assembly.SourceMappings);
            }
            catch (Exception ex)
            {
                diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateFailure(
                    DynamicSqlDiagnosticCodes.InternalFailure,
                    "Unexpected Dynamic SQL generation failure: " +
                    ex.GetType().Name + ": " + ex.Message,
                    DynamicSqlDiagnosticKind.Internal,
                    constructName: "Pipeline"));

                return DynamicSqlDiagnosticsBuilder.BuildResult(
                    DynamicSqlGenerationStatus.Failed,
                    DynamicSqlGenerationEligibility.Ready,
                    generatedSql: null,
                    parameters: null,
                    diagnostics,
                    sourceMappings: null);
            }
        }

        private static DynamicSqlGenerationResult BuildRejected(
            IReadOnlyList<DynamicSqlGenerationDiagnostic> diagnostics)
        {
            return DynamicSqlDiagnosticsBuilder.BuildResult(
                DynamicSqlGenerationStatus.Rejected,
                DynamicSqlGenerationEligibility.Rejected,
                generatedSql: null,
                parameters: null,
                diagnostics,
                sourceMappings: null);
        }

        private static DynamicSqlGenerationResult BuildManualReview(
            IReadOnlyList<DynamicSqlGenerationDiagnostic> diagnostics)
        {
            return DynamicSqlDiagnosticsBuilder.BuildResult(
                DynamicSqlGenerationStatus.RequiresManualReview,
                DynamicSqlGenerationEligibility.RequiresManualReview,
                generatedSql: null,
                parameters: null,
                diagnostics,
                sourceMappings: null);
        }

        private static DynamicSqlGenerationResult BuildStageNonSuccess(
            IReadOnlyList<DynamicSqlGenerationDiagnostic> diagnostics,
            DynamicSqlGenerationEligibility stageEligibility)
        {
            if (HasRejection(diagnostics))
            {
                return BuildRejected(diagnostics);
            }

            if (diagnostics.Any(d => d.RequiresManualReview))
            {
                return BuildManualReview(diagnostics);
            }

            return DynamicSqlDiagnosticsBuilder.BuildResult(
                DynamicSqlGenerationStatus.Failed,
                stageEligibility,
                generatedSql: null,
                parameters: null,
                diagnostics,
                sourceMappings: null);
        }

        private static bool HasRejection(
            IReadOnlyCollection<DynamicSqlGenerationDiagnostic> diagnostics)
        {
            return diagnostics.Any(d =>
                d.Severity == DynamicSqlDiagnosticSeverity.Error &&
                !d.RequiresManualReview);
        }
    }
}
