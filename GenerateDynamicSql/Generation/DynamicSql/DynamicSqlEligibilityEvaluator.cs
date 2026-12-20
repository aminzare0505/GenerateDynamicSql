using GenerateDynamicSql.Models.DynamicSql;
using GenerateDynamicSql.Models.Join;
using GenerateDynamicSql.Models.Results.Join;

namespace GenerateDynamicSql.Generation.DynamicSql
{
    /// <summary>
    /// Computes eligibility from validation findings, the full-source
    /// scope-sensitivity scan, Analysis Model statuses, and the Section 8A
    /// module metadata and permission preconditions. Hard gates are never
    /// lowered by options.
    /// </summary>
    internal sealed class DynamicSqlEligibilityEvaluator
    {
        public DynamicSqlGenerationEligibility Evaluate(
            DynamicSqlGenerationRequest request,
            DynamicSqlScanResult scan,
            ICollection<DynamicSqlGenerationDiagnostic> diagnostics)
        {
            var analysis = request.Analysis;

            EvaluateAnalysisModel(analysis, diagnostics);
            EvaluateModuleMetadata(request.Procedure, diagnostics);
            EvaluatePermissionPrecondition(request.Options, scan, diagnostics);

            return DynamicSqlDiagnosticsBuilder.Classify(diagnostics.ToList());
        }

        private static void EvaluateAnalysisModel(
            SqlJoinUsageAnalysisResult analysis,
            ICollection<DynamicSqlGenerationDiagnostic> diagnostics)
        {
            var otherPredicateFragmentIds = new HashSet<int>();

            foreach (var predicate in analysis.Predicates)
            {
                if (predicate?.Fragment == null)
                    continue;

                if (predicate.PredicateType == SqlPredicateType.Other)
                    otherPredicateFragmentIds.Add(predicate.Fragment.FragmentId);
            }

            var mergeReported = diagnostics.Any(d =>
                d.Code == DynamicSqlDiagnosticCodes.MergeStatement);

            foreach (var scope in analysis.QueryScopes)
            {
                if (scope == null)
                    continue;

                if (scope.StatementKind == SqlStatementKind.Merge && !mergeReported)
                {
                    mergeReported = true;
                    diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateManualReview(
                        DynamicSqlDiagnosticCodes.MergeStatement,
                        $"Query scope {scope.ScopeId} belongs to a MERGE statement, which is not eligible for preservation-only generation.",
                        kind: DynamicSqlDiagnosticKind.UnsupportedConstruct,
                        sourceOffset: scope.StartOffset,
                        scopeId: scope.ScopeId,
                        constructName: "MERGE"));
                }

                switch (scope.AnalysisStatus)
                {
                    case SqlAnalysisStatus.Unsupported:
                    case SqlAnalysisStatus.Unknown:
                        diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateManualReview(
                            DynamicSqlDiagnosticCodes.UnsupportedOrUnknownAnalysis,
                            $"Query scope {scope.ScopeId} has analysis status '{scope.AnalysisStatus}'; binding or dependency safety cannot be established.",
                            kind: DynamicSqlDiagnosticKind.ManualReview,
                            sourceOffset: scope.StartOffset,
                            scopeId: scope.ScopeId,
                            constructName: "Scope:" + scope.QueryKind));
                        break;

                    case SqlAnalysisStatus.Ambiguous:
                        diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateWarning(
                            DynamicSqlDiagnosticCodes.AmbiguousAnalysisPreserved,
                            $"Query scope {scope.ScopeId} has ambiguous/unqualified-column analysis; it is preserved verbatim without transformation under Mode A.",
                            sourceOffset: scope.StartOffset,
                            scopeId: scope.ScopeId,
                            constructName: "Scope:" + scope.QueryKind));
                        break;

                    case SqlAnalysisStatus.PartiallyAnalyzed:
                        diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateWarning(
                            DynamicSqlDiagnosticCodes.PartialAnalysisPreserved,
                            $"Query scope {scope.ScopeId} is partially analyzed; its SQL is preserved verbatim with closure and output validation under Mode A.",
                            sourceOffset: scope.StartOffset,
                            scopeId: scope.ScopeId,
                            constructName: "Scope:" + scope.QueryKind));
                        break;

                    case SqlAnalysisStatus.RequiresManualReview:
                        if (scope.StatementKind != SqlStatementKind.Merge)
                        {
                            diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateWarning(
                                DynamicSqlDiagnosticCodes.PartialAnalysisPreserved,
                                $"Query scope {scope.ScopeId} is marked RequiresManualReview in the model; Mode A preserves it verbatim only when all Section 8A hard gates pass.",
                                sourceOffset: scope.StartOffset,
                                scopeId: scope.ScopeId,
                                constructName: "Scope:" + scope.QueryKind));
                        }
                        break;
                }
            }

            foreach (var fragment in analysis.Fragments)
            {
                if (fragment == null)
                    continue;

                switch (fragment.AnalysisStatus)
                {
                    case SqlAnalysisStatus.Unsupported:
                    case SqlAnalysisStatus.Unknown:
                        diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateManualReview(
                            DynamicSqlDiagnosticCodes.UnsupportedOrUnknownAnalysis,
                            $"Fragment {fragment.FragmentId} has analysis status '{fragment.AnalysisStatus}'; binding or dependency safety cannot be established.",
                            kind: DynamicSqlDiagnosticKind.ManualReview,
                            sourceOffset: fragment.StartOffset,
                            scopeId: fragment.ScopeId,
                            fragmentId: fragment.FragmentId,
                            constructName: "Fragment:" + fragment.Clause));
                        continue;
                }

                if (fragment.HasUnqualifiedColumnReferences ||
                    fragment.AnalysisStatus == SqlAnalysisStatus.Ambiguous)
                {
                    diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateWarning(
                        DynamicSqlDiagnosticCodes.AmbiguousAnalysisPreserved,
                        $"Fragment {fragment.FragmentId} contains ambiguous/unqualified-column signals; it is preserved verbatim without transformation under Mode A.",
                        sourceOffset: fragment.StartOffset,
                        scopeId: fragment.ScopeId,
                        fragmentId: fragment.FragmentId,
                        constructName: "Fragment:" + fragment.Clause));
                    continue;
                }

                if (fragment.AnalysisStatus == SqlAnalysisStatus.PartiallyAnalyzed)
                {
                    diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateWarning(
                        DynamicSqlDiagnosticCodes.PartialAnalysisPreserved,
                        $"Fragment {fragment.FragmentId} is partially analyzed; it is preserved verbatim with closure and output validation under Mode A.",
                        sourceOffset: fragment.StartOffset,
                        scopeId: fragment.ScopeId,
                        fragmentId: fragment.FragmentId,
                        constructName: "Fragment:" + fragment.Clause));
                }
                else if (fragment.AnalysisStatus ==
                             SqlAnalysisStatus.RequiresManualReview &&
                         !otherPredicateFragmentIds.Contains(fragment.FragmentId))
                {
                    diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateWarning(
                        DynamicSqlDiagnosticCodes.PartialAnalysisPreserved,
                        $"Fragment {fragment.FragmentId} is marked RequiresManualReview in the model; Mode A preserves it verbatim only when all Section 8A hard gates pass.",
                        sourceOffset: fragment.StartOffset,
                        scopeId: fragment.ScopeId,
                        fragmentId: fragment.FragmentId,
                        constructName: "Fragment:" + fragment.Clause));
                }
            }

            foreach (var predicate in analysis.Predicates)
            {
                if (predicate?.Fragment == null)
                    continue;

                var fragment = predicate.Fragment;

                if (fragment.AnalysisStatus is
                    SqlAnalysisStatus.Unsupported or
                    SqlAnalysisStatus.Unknown)
                {
                    diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateManualReview(
                        DynamicSqlDiagnosticCodes.UnsupportedOrUnknownAnalysis,
                        $"Predicate {predicate.PredicateId} has analysis status '{fragment.AnalysisStatus}'; binding or dependency safety cannot be established.",
                        kind: DynamicSqlDiagnosticKind.ManualReview,
                        sourceOffset: fragment.StartOffset,
                        scopeId: predicate.ScopeId,
                        predicateId: predicate.PredicateId,
                        fragmentId: fragment.FragmentId,
                        constructName: "Predicate:" + predicate.PredicateType));
                    continue;
                }

                if (predicate.PredicateType == SqlPredicateType.Unknown)
                {
                    diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateManualReview(
                        DynamicSqlDiagnosticCodes.UnsupportedOrUnknownAnalysis,
                        $"Predicate {predicate.PredicateId} has unknown predicate type; binding or dependency safety cannot be established.",
                        kind: DynamicSqlDiagnosticKind.ManualReview,
                        sourceOffset: fragment.StartOffset,
                        scopeId: predicate.ScopeId,
                        predicateId: predicate.PredicateId,
                        fragmentId: fragment.FragmentId,
                        constructName: "Predicate:Unknown"));
                }

                if (predicate.PredicateType == SqlPredicateType.Other)
                {
                    diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateWarning(
                        DynamicSqlDiagnosticCodes.OtherPredicatePreserved,
                        $"Predicate {predicate.PredicateId} is an Other predicate leaf; it is preserved verbatim with closure validation and no rewrite under Mode A.",
                        sourceOffset: fragment.StartOffset,
                        scopeId: predicate.ScopeId,
                        predicateId: predicate.PredicateId,
                        fragmentId: fragment.FragmentId,
                        constructName: "Predicate:Other"));
                    continue;
                }

                if (fragment.AnalysisStatus == SqlAnalysisStatus.Ambiguous)
                {
                    diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateWarning(
                        DynamicSqlDiagnosticCodes.AmbiguousAnalysisPreserved,
                        $"Predicate {predicate.PredicateId} is ambiguous; it is preserved verbatim without transformation under Mode A.",
                        sourceOffset: fragment.StartOffset,
                        scopeId: predicate.ScopeId,
                        predicateId: predicate.PredicateId,
                        fragmentId: fragment.FragmentId,
                        constructName: "Predicate:" + predicate.PredicateType));
                }
                else if (fragment.AnalysisStatus ==
                         SqlAnalysisStatus.PartiallyAnalyzed)
                {
                    diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateWarning(
                        DynamicSqlDiagnosticCodes.PartialAnalysisPreserved,
                        $"Predicate {predicate.PredicateId} is partially analyzed; it is preserved verbatim with closure output validation under Mode A.",
                        sourceOffset: fragment.StartOffset,
                        scopeId: predicate.ScopeId,
                        predicateId: predicate.PredicateId,
                        fragmentId: fragment.FragmentId,
                        constructName: "Predicate:" + predicate.PredicateType));
                }
            }

            foreach (var join in analysis.Joins)
            {
                if (join == null)
                    continue;

                switch (join.AnalysisStatus)
                {
                    case SqlAnalysisStatus.Unsupported:
                    case SqlAnalysisStatus.Unknown:
                        diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateManualReview(
                            DynamicSqlDiagnosticCodes.UnsupportedOrUnknownAnalysis,
                            $"JOIN on scope {join.ScopeId} has analysis status '{join.AnalysisStatus}'; binding or dependency safety cannot be established.",
                            kind: DynamicSqlDiagnosticKind.ManualReview,
                            sourceOffset: null,
                            scopeId: join.ScopeId,
                            constructName: "JOIN:" + join.TableName));
                        continue;
                }

                if (join.AnalysisStatus == SqlAnalysisStatus.Ambiguous ||
                    join.HasUnqualifiedColumnReferences)
                {
                    diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateWarning(
                        DynamicSqlDiagnosticCodes.AmbiguousAnalysisPreserved,
                        $"JOIN on scope {join.ScopeId} has ambiguous/unqualified-column signals; the JOIN is preserved verbatim without transformation under Mode A.",
                        sourceOffset: null,
                        scopeId: join.ScopeId,
                        constructName: "JOIN:" + join.TableName));
                }
                else if (join.AnalysisStatus is
                         SqlAnalysisStatus.PartiallyAnalyzed or
                         SqlAnalysisStatus.RequiresManualReview)
                {
                    diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateWarning(
                        DynamicSqlDiagnosticCodes.PartialAnalysisPreserved,
                        $"JOIN on scope {join.ScopeId} is partially analyzed/has manual-review signals; the JOIN is preserved verbatim without transformation under Mode A.",
                        sourceOffset: null,
                        scopeId: join.ScopeId,
                        constructName: "JOIN:" + join.TableName));
                }
            }

            foreach (var modification in analysis.DataModifications)
            {
                if (modification == null)
                    continue;

                if (modification.HasUnresolvedSetClauseColumns)
                {
                    diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateManualReview(
                        DynamicSqlDiagnosticCodes.UnresolvedDmlMetadata,
                        $"Data modification on scope {modification.ScopeId} has unresolved SET-clause target columns; the model cannot verify binding/dependency safety.",
                        kind: DynamicSqlDiagnosticKind.ManualReview,
                        scopeId: modification.ScopeId,
                        constructName: "SET clause"));
                }

                if (modification.HasFunctionCallSetClauses)
                {
                    diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateWarning(
                        DynamicSqlDiagnosticCodes.FunctionCallSetPreserved,
                        $"Data modification on scope {modification.ScopeId} contains function-call SET clauses; it is preserved verbatim with no rewrite.",
                        scopeId: modification.ScopeId,
                        constructName: "FunctionCallSetClause"));
                }

                if (string.IsNullOrWhiteSpace(modification.TargetTableName) ||
                    modification.TargetSourceKind == SqlTableSourceKind.Unknown ||
                    modification.StatementKind is
                        SqlStatementKind.Unknown or
                        SqlStatementKind.Merge)
                {
                    diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateManualReview(
                        DynamicSqlDiagnosticCodes.UnresolvedDmlMetadata,
                        $"Data modification on scope {modification.ScopeId} has unresolved target/statement metadata (kind={modification.StatementKind}, sourceKind={modification.TargetSourceKind}).",
                        kind: DynamicSqlDiagnosticKind.ManualReview,
                        scopeId: modification.ScopeId,
                        constructName: "DML target"));
                }
                else if (modification.TargetSourceKind is not
                         (SqlTableSourceKind.NamedTable or
                          SqlTableSourceKind.TableVariable))
                {
                    diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateWarning(
                        DynamicSqlDiagnosticCodes.PartialAnalysisPreserved,
                        $"Data modification on scope {modification.ScopeId} targets a non-named/non-table-variable source ({modification.TargetSourceKind}); it is preserved verbatim with closure validation only.",
                        scopeId: modification.ScopeId,
                        constructName: "DML target:" + modification.TargetSourceKind));
                }
            }
        }

        private static void EvaluateModuleMetadata(
            DynamicSqlStoredProcedureInfo procedure,
            ICollection<DynamicSqlGenerationDiagnostic> diagnostics)
        {
            if (procedure.AnsiNullsOn == null ||
                procedure.QuotedIdentifierOn == null)
            {
                var missing = new List<string>();
                if (procedure.AnsiNullsOn == null)
                    missing.Add("ANSI_NULLS");
                if (procedure.QuotedIdentifierOn == null)
                    missing.Add("QUOTED_IDENTIFIER");

                diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateManualReview(
                    DynamicSqlDiagnosticCodes.ModuleSetOptionMetadata,
                    "Creation-time module SET metadata is missing/unknown for: " +
                    string.Join(", ", missing) +
                    ". Initial Mode A requires both settings supplied from catalog metadata.",
                    constructName: "ModuleSetOptions"));
            }

            if (procedure.AnsiNullsOn == false ||
                procedure.QuotedIdentifierOn == false)
            {
                var off = new List<string>();
                if (procedure.AnsiNullsOn == false)
                    off.Add("ANSI_NULLS");
                if (procedure.QuotedIdentifierOn == false)
                    off.Add("QUOTED_IDENTIFIER");

                diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateManualReview(
                    DynamicSqlDiagnosticCodes.ModuleSetOptionMetadata,
                    "Creation-time module SET option is OFF for: " +
                    string.Join(", ", off) +
                    ". OFF settings are outside initial Mode A scope and require manual review.",
                    constructName: "ModuleSetOptions"));
            }
        }

        private static void EvaluatePermissionPrecondition(
            DynamicSqlGenerationOptions options,
            DynamicSqlScanResult scan,
            ICollection<DynamicSqlGenerationDiagnostic> diagnostics)
        {
            if (!scan.RequiresCallerPermissionAcknowledgement)
                return;

            if (!options.CallerPermissionsVerified)
            {
                diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateManualReview(
                    DynamicSqlDiagnosticCodes.CallerPermissionsUnverified,
                    "The body references schema objects or executes procedures, and CallerPermissionsVerified is false. Ownership chaining does not apply to dynamic SQL; caller/deployment permission verification is required.",
                    kind: DynamicSqlDiagnosticKind.ManualReview,
                    constructName: "CallerPermissions"));
                return;
            }

            diagnostics.Add(DynamicSqlDiagnosticsBuilder.CreateInformation(
                DynamicSqlDiagnosticCodes.CallerPermissionsAcknowledged,
                "CallerPermissionsVerified was acknowledged by the caller/deployment for schema objects/procedures referenced by the dynamic batch.",
                constructName: "CallerPermissions"));
        }
    }
}
