using System.Globalization;
using GenerateDynamicSql.Models.DynamicSql;
using GenerateDynamicSql.Models.Join;
using GenerateDynamicSql.Models.Results.Join;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace GenerateDynamicSql.Generation.DynamicSql
{
    /// <summary>
    /// Validates the Analysis Model snapshot and proves its scopes,
    /// predicates, fragments, usages, and declarations correspond to the
    /// reparsed original script.
    /// </summary>
    internal sealed class DynamicSqlAnalysisValidator
    {
        public IReadOnlyList<DynamicSqlGenerationDiagnostic> Validate(
            DynamicSqlGenerationRequest request,
            DynamicSqlSourceInfo source)
        {
            var diagnostics = new List<DynamicSqlGenerationDiagnostic>();
            var analysis = request.Analysis;

            if (analysis == null)
                return diagnostics;

            if (analysis.Joins == null ||
                analysis.DataModifications == null ||
                analysis.QueryScopes == null ||
                analysis.Predicates == null ||
                analysis.Fragments == null ||
                analysis.Parameters == null)
            {
                AddRejected(
                    diagnostics,
                    DynamicSqlDiagnosticCodes.AnalysisModelInvalid,
                    "Analysis collections must not be null.");
                return diagnostics;
            }

            ValidateCollections(analysis, diagnostics);

            if (diagnostics.Any(d => IsRejection(d)))
                return diagnostics;

            var scriptLength = source.OriginalScript.Length;
            var scopesById = ValidateScopes(
                analysis,
                source,
                scriptLength,
                diagnostics);

            if (diagnostics.Any(d => IsRejection(d)))
                return diagnostics;

            var fragmentsById = ValidateFragments(
                analysis,
                source,
                scopesById,
                scriptLength,
                diagnostics);

            if (diagnostics.Any(d => IsRejection(d)))
                return diagnostics;

            var predicatesById = ValidatePredicates(
                analysis,
                source,
                scopesById,
                fragmentsById,
                diagnostics);

            if (diagnostics.Any(d => IsRejection(d)))
                return diagnostics;

            ValidateJoinsAndDataModifications(
                analysis,
                scopesById,
                diagnostics);

            if (diagnostics.Any(d => IsRejection(d)))
                return diagnostics;

            ValidateParameters(
                analysis,
                source,
                scopesById,
                fragmentsById,
                predicatesById,
                scriptLength,
                diagnostics);

            if (diagnostics.Any(d => IsRejection(d)))
                return diagnostics;

            ValidateDeclarationsAgainstAst(
                analysis,
                source,
                diagnostics);

            return diagnostics;
        }

        private static void ValidateCollections(
            SqlJoinUsageAnalysisResult analysis,
            ICollection<DynamicSqlGenerationDiagnostic> diagnostics)
        {
            if (analysis.Joins.Any(x => x == null))
                AddRejected(diagnostics, DynamicSqlDiagnosticCodes.AnalysisModelInvalid, "Analysis.Joins contains a null entry.");

            if (analysis.DataModifications.Any(x => x == null))
                AddRejected(diagnostics, DynamicSqlDiagnosticCodes.AnalysisModelInvalid, "Analysis.DataModifications contains a null entry.");

            if (analysis.QueryScopes.Any(x => x == null))
                AddRejected(diagnostics, DynamicSqlDiagnosticCodes.AnalysisModelInvalid, "Analysis.QueryScopes contains a null entry.");

            if (analysis.Predicates.Any(x => x == null))
                AddRejected(diagnostics, DynamicSqlDiagnosticCodes.AnalysisModelInvalid, "Analysis.Predicates contains a null entry.");

            if (analysis.Fragments.Any(x => x == null))
                AddRejected(diagnostics, DynamicSqlDiagnosticCodes.AnalysisModelInvalid, "Analysis.Fragments contains a null entry.");

            if (analysis.Parameters.Any(x => x == null))
                AddRejected(diagnostics, DynamicSqlDiagnosticCodes.AnalysisModelInvalid, "Analysis.Parameters contains a null entry.");
        }

        private static Dictionary<int, SqlQueryScopeInfo> ValidateScopes(
            SqlJoinUsageAnalysisResult analysis,
            DynamicSqlSourceInfo source,
            int scriptLength,
            ICollection<DynamicSqlGenerationDiagnostic> diagnostics)
        {
            var scopesById = new Dictionary<int, SqlQueryScopeInfo>();
            var seenIds = new HashSet<int>();

            foreach (var scope in analysis.QueryScopes)
            {
                if (scope == null)
                    continue;

                if (!seenIds.Add(scope.ScopeId))
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.ModelReferentialIntegrity,
                        $"Duplicate scope ID {scope.ScopeId}.",
                        scopeId: scope.ScopeId);
                    continue;
                }

                scopesById[scope.ScopeId] = scope;

                if (scope.Tables == null ||
                    scope.Aliases == null ||
                    scope.OuterReferencedAliases == null ||
                    scope.ChildScopeIds == null)
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.AnalysisModelInvalid,
                        $"Scope {scope.ScopeId} has a null collection.",
                        scopeId: scope.ScopeId);
                    continue;
                }

                if (scope.Tables.Any(t => t == null || string.IsNullOrWhiteSpace(t.TableName)))
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.AnalysisModelInvalid,
                        $"Scope {scope.ScopeId} contains an invalid table entry.",
                        scopeId: scope.ScopeId);
                }

                foreach (var table in scope.Tables)
                {
                    if (table != null && table.TableIdentifiers == null)
                    {
                        AddRejected(
                            diagnostics,
                            DynamicSqlDiagnosticCodes.AnalysisModelInvalid,
                            $"Scope {scope.ScopeId} table '{table.TableName}' has a null identifier collection.",
                            scopeId: scope.ScopeId);
                    }
                }

                if (scope.Aliases.Any(string.IsNullOrWhiteSpace) ||
                    scope.OuterReferencedAliases.Any(string.IsNullOrWhiteSpace))
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.AnalysisModelInvalid,
                        $"Scope {scope.ScopeId} contains a blank alias.",
                        scopeId: scope.ScopeId);
                }

                if (!IsOffsetInBounds(scope.StartOffset, scope.FragmentLength, scriptLength))
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.ModelOffsetOutOfBounds,
                        $"Scope {scope.ScopeId} span [{scope.StartOffset}, {scope.FragmentLength}] is outside OriginalScript.",
                        scopeId: scope.ScopeId,
                        sourceOffset: scope.StartOffset);
                    continue;
                }

                var anchorMatches = source.AstIndex.QueryRoots.Where(root =>
                    root.StartOffset == scope.StartOffset &&
                    root.Length == scope.FragmentLength &&
                    (scope.QueryKind == SqlQueryScopeKind.Unknown ||
                     root.QueryKind == scope.QueryKind)).ToList();

                if (anchorMatches.Count == 0)
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.ScopeAnchorMismatch,
                        $"Scope {scope.ScopeId} ({scope.QueryKind}) at [{scope.StartOffset}, {scope.FragmentLength}] does not anchor to a matching query specification in OriginalScript.",
                        scopeId: scope.ScopeId,
                        sourceOffset: scope.StartOffset,
                        constructName: scope.QueryKind.ToString());
                }

                if (scope.QueryKind == SqlQueryScopeKind.Update &&
                    scope.StatementKind is not (SqlStatementKind.Update or SqlStatementKind.Unknown))
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.ScopeAnchorMismatch,
                        $"Scope {scope.ScopeId} has Update query kind but incompatible statement kind {scope.StatementKind}.",
                        scopeId: scope.ScopeId);
                }

                if (scope.QueryKind == SqlQueryScopeKind.Delete &&
                    scope.StatementKind is not (SqlStatementKind.Delete or SqlStatementKind.Unknown))
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.ScopeAnchorMismatch,
                        $"Scope {scope.ScopeId} has Delete query kind but incompatible statement kind {scope.StatementKind}.",
                        scopeId: scope.ScopeId);
                }

                if (scope.QueryKind == SqlQueryScopeKind.Select &&
                    scope.StatementKind is not (SqlStatementKind.Select or
                        SqlStatementKind.Insert or
                        SqlStatementKind.Update or
                        SqlStatementKind.Delete or
                        SqlStatementKind.Merge or
                        SqlStatementKind.Unknown))
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.ScopeAnchorMismatch,
                        $"Scope {scope.ScopeId} has Select query kind but incompatible statement kind {scope.StatementKind}.",
                        scopeId: scope.ScopeId);
                }
            }

            ValidateScopeHierarchy(scopesById, diagnostics);
            return scopesById;
        }

        private static void ValidateScopeHierarchy(
            IReadOnlyDictionary<int, SqlQueryScopeInfo> scopesById,
            ICollection<DynamicSqlGenerationDiagnostic> diagnostics)
        {
            foreach (var scope in scopesById.Values)
            {
                if (scope.ParentScopeId.HasValue)
                {
                    if (!scopesById.TryGetValue(scope.ParentScopeId.Value, out var parent))
                    {
                        AddRejected(
                            diagnostics,
                            DynamicSqlDiagnosticCodes.ModelReferentialIntegrity,
                            $"Scope {scope.ScopeId} references missing parent scope {scope.ParentScopeId.Value}.",
                            scopeId: scope.ScopeId);
                    }
                    else
                    {
                        if (!parent.ChildScopeIds.Contains(scope.ScopeId))
                        {
                            AddRejected(
                                diagnostics,
                                DynamicSqlDiagnosticCodes.ModelReferentialIntegrity,
                                $"Scope {scope.ScopeId} is not listed in parent scope {parent.ScopeId}'s ChildScopeIds.",
                                scopeId: scope.ScopeId);
                        }

                        if (!IsContained(scope, parent))
                        {
                            AddRejected(
                                diagnostics,
                                DynamicSqlDiagnosticCodes.ScopeAnchorMismatch,
                                $"Child scope {scope.ScopeId} span is not contained within parent scope {parent.ScopeId}.",
                                scopeId: scope.ScopeId);
                        }
                    }
                }

                var seenChildren = new HashSet<int>();
                foreach (var childId in scope.ChildScopeIds)
                {
                    if (!seenChildren.Add(childId))
                    {
                        AddRejected(
                            diagnostics,
                            DynamicSqlDiagnosticCodes.ModelReferentialIntegrity,
                            $"Scope {scope.ScopeId} lists child scope {childId} more than once.",
                            scopeId: scope.ScopeId);
                    }

                    if (!scopesById.TryGetValue(childId, out var child))
                    {
                        AddRejected(
                            diagnostics,
                            DynamicSqlDiagnosticCodes.ModelReferentialIntegrity,
                            $"Scope {scope.ScopeId} references missing child scope {childId}.",
                            scopeId: scope.ScopeId);
                    }
                    else if (child.ParentScopeId != scope.ScopeId)
                    {
                        AddRejected(
                            diagnostics,
                            DynamicSqlDiagnosticCodes.ModelReferentialIntegrity,
                            $"Child scope {childId} of scope {scope.ScopeId} does not point back to its parent.",
                            scopeId: scope.ScopeId);
                    }
                }
            }

            var state = new Dictionary<int, int>();
            foreach (var scopeId in scopesById.Keys)
            {
                if (DetectScopeCycle(scopeId, scopesById, state))
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.ModelReferentialIntegrity,
                        "Query scope parent/child relationships contain a cycle.",
                        scopeId: scopeId);
                    break;
                }
            }
        }

        private static bool DetectScopeCycle(
            int scopeId,
            IReadOnlyDictionary<int, SqlQueryScopeInfo> scopesById,
            IDictionary<int, int> state)
        {
            if (state.TryGetValue(scopeId, out var currentState))
                return currentState == 1;

            state[scopeId] = 1;

            if (scopesById.TryGetValue(scopeId, out var scope) &&
                scope.ParentScopeId.HasValue &&
                scopesById.ContainsKey(scope.ParentScopeId.Value) &&
                DetectScopeCycle(scope.ParentScopeId.Value, scopesById, state))
            {
                state[scopeId] = 2;
                return true;
            }

            state[scopeId] = 2;
            return false;
        }

        private static Dictionary<int, SqlQueryFragmentInfo> ValidateFragments(
            SqlJoinUsageAnalysisResult analysis,
            DynamicSqlSourceInfo source,
            IReadOnlyDictionary<int, SqlQueryScopeInfo> scopesById,
            int scriptLength,
            ICollection<DynamicSqlGenerationDiagnostic> diagnostics)
        {
            var fragmentsById = new Dictionary<int, SqlQueryFragmentInfo>();

            foreach (var fragment in analysis.Fragments)
            {
                if (fragment == null)
                    continue;

                if (fragmentsById.ContainsKey(fragment.FragmentId))
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.ModelReferentialIntegrity,
                        $"Duplicate fragment ID {fragment.FragmentId}.",
                        fragmentId: fragment.FragmentId);
                    continue;
                }

                fragmentsById[fragment.FragmentId] = fragment;

                if (fragment.ReferencedColumns == null ||
                    fragment.ReferencedParameters == null ||
                    fragment.Text == null)
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.AnalysisModelInvalid,
                        $"Fragment {fragment.FragmentId} has a null required member.",
                        fragmentId: fragment.FragmentId);
                    continue;
                }

                if (fragment.ReferencedColumns.Any(string.IsNullOrWhiteSpace) ||
                    fragment.ReferencedParameters.Any(string.IsNullOrWhiteSpace))
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.AnalysisModelInvalid,
                        $"Fragment {fragment.FragmentId} contains a blank reference entry.",
                        fragmentId: fragment.FragmentId);
                }

                if (!IsOffsetInBounds(
                        fragment.StartOffset,
                        fragment.FragmentLength,
                        scriptLength))
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.ModelOffsetOutOfBounds,
                        $"Fragment {fragment.FragmentId} span [{fragment.StartOffset}, {fragment.FragmentLength}] is outside OriginalScript.",
                        fragmentId: fragment.FragmentId,
                        sourceOffset: fragment.StartOffset);
                    continue;
                }

                SqlQueryScopeInfo? scope = null;

                if (fragment.ScopeId.HasValue)
                {
                    if (!scopesById.TryGetValue(fragment.ScopeId.Value, out scope))
                    {
                        AddRejected(
                            diagnostics,
                            DynamicSqlDiagnosticCodes.ModelReferentialIntegrity,
                            $"Fragment {fragment.FragmentId} references missing scope {fragment.ScopeId.Value}.",
                            fragmentId: fragment.FragmentId);
                    }
                    else if (!IsSpanWithin(
                                 fragment.StartOffset,
                                 fragment.FragmentLength,
                                 scope.StartOffset,
                                 scope.FragmentLength))
                    {
                        AddRejected(
                            diagnostics,
                            DynamicSqlDiagnosticCodes.PredicateAnchorMismatch,
                            $"Fragment {fragment.FragmentId} span is outside scope {scope.ScopeId}.",
                            scopeId: scope.ScopeId,
                            fragmentId: fragment.FragmentId);
                    }
                }

                var expressionAnchors = source.AstIndex.BooleanExpressions
                    .Where(expression =>
                        expression.StartOffset == fragment.StartOffset &&
                        expression.Length == fragment.FragmentLength)
                    .ToList();

                if (expressionAnchors.Count == 0)
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.PredicateAnchorMismatch,
                        $"Fragment {fragment.FragmentId} span [{fragment.StartOffset}, {fragment.FragmentLength}] does not anchor to a boolean expression in OriginalScript.",
                        fragmentId: fragment.FragmentId,
                        sourceOffset: fragment.StartOffset);
                }
            }

            return fragmentsById;
        }

        private static Dictionary<int, SqlPredicateInfo> ValidatePredicates(
            SqlJoinUsageAnalysisResult analysis,
            DynamicSqlSourceInfo source,
            IReadOnlyDictionary<int, SqlQueryScopeInfo> scopesById,
            IReadOnlyDictionary<int, SqlQueryFragmentInfo> fragmentsById,
            ICollection<DynamicSqlGenerationDiagnostic> diagnostics)
        {
            var predicatesById = new Dictionary<int, SqlPredicateInfo>();

            foreach (var predicate in analysis.Predicates)
            {
                if (predicate == null)
                    continue;

                if (predicatesById.ContainsKey(predicate.PredicateId))
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.ModelReferentialIntegrity,
                        $"Duplicate predicate ID {predicate.PredicateId}.",
                        predicateId: predicate.PredicateId);
                    continue;
                }

                predicatesById[predicate.PredicateId] = predicate;

                if (predicate.Fragment == null)
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.AnalysisModelInvalid,
                        $"Predicate {predicate.PredicateId} has no fragment.",
                        predicateId: predicate.PredicateId);
                    continue;
                }

                var fragment = predicate.Fragment;

                if (!fragmentsById.TryGetValue(fragment.FragmentId, out var registeredFragment))
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.ModelReferentialIntegrity,
                        $"Predicate {predicate.PredicateId} references missing fragment {fragment.FragmentId}.",
                        predicateId: predicate.PredicateId,
                        fragmentId: fragment.FragmentId);
                }
                else if (!ReferenceEquals(fragment, registeredFragment) &&
                         (fragment.ScopeId != registeredFragment.ScopeId ||
                          fragment.Clause != registeredFragment.Clause ||
                          fragment.StartOffset != registeredFragment.StartOffset ||
                          fragment.FragmentLength != registeredFragment.FragmentLength ||
                          fragment.AnalysisStatus != registeredFragment.AnalysisStatus))
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.ModelReferentialIntegrity,
                        $"Predicate {predicate.PredicateId} fragment {fragment.FragmentId} does not match the registered fragment.",
                        predicateId: predicate.PredicateId,
                        fragmentId: fragment.FragmentId);
                }

                if (predicate.ScopeId.HasValue)
                {
                    if (!scopesById.ContainsKey(predicate.ScopeId.Value))
                    {
                        AddRejected(
                            diagnostics,
                            DynamicSqlDiagnosticCodes.ModelReferentialIntegrity,
                            $"Predicate {predicate.PredicateId} references missing scope {predicate.ScopeId.Value}.",
                            predicateId: predicate.PredicateId);
                    }
                    else if (fragment.ScopeId.HasValue &&
                             predicate.ScopeId != fragment.ScopeId)
                    {
                        AddRejected(
                            diagnostics,
                            DynamicSqlDiagnosticCodes.ModelReferentialIntegrity,
                            $"Predicate {predicate.PredicateId} scope does not match its fragment scope.",
                            predicateId: predicate.PredicateId,
                            fragmentId: fragment.FragmentId);
                    }
                }

            }

            // Parent references may point to predicates declared later in the
            // collection; validate all parent relationships after every
            // predicate has been indexed so results do not depend on order.
            var allPredicateIds = analysis.Predicates
                .Where(p => p != null)
                .Select(p => p.PredicateId)
                .ToHashSet();

            foreach (var predicate in predicatesById.Values)
            {
                if (!predicate.ParentPredicateId.HasValue)
                    continue;

                var parentPredicateId = predicate.ParentPredicateId.Value;

                if (!allPredicateIds.Contains(parentPredicateId))
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.ModelReferentialIntegrity,
                        $"Predicate {predicate.PredicateId} references missing parent predicate {parentPredicateId}.",
                        predicateId: predicate.PredicateId);
                    continue;
                }

                if (!predicatesById.TryGetValue(parentPredicateId, out var parent))
                    continue;

                if (predicate.ScopeId != parent.ScopeId)
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.ModelReferentialIntegrity,
                        $"Predicate {predicate.PredicateId} and parent predicate {parent.PredicateId} belong to different scopes.",
                        predicateId: predicate.PredicateId);
                }

                var parentFragment = parent.Fragment;
                var fragment = predicate.Fragment;

                if (parentFragment != null &&
                    fragment != null &&
                    !IsSpanWithin(
                        fragment.StartOffset,
                        fragment.FragmentLength,
                        parentFragment.StartOffset,
                        parentFragment.FragmentLength))
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.PredicateAnchorMismatch,
                        $"Predicate {predicate.PredicateId} span is not contained within parent predicate {parent.PredicateId}.",
                        predicateId: predicate.PredicateId);
                }
            }

            var state = new Dictionary<int, int>();
            foreach (var predicateId in predicatesById.Keys)
            {
                if (DetectPredicateCycle(predicateId, predicatesById, state))
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.ModelReferentialIntegrity,
                        "Predicate parent chains contain a cycle.",
                        predicateId: predicateId);
                    break;
                }
            }

            return predicatesById;
        }

        private static bool DetectPredicateCycle(
            int predicateId,
            IReadOnlyDictionary<int, SqlPredicateInfo> predicatesById,
            IDictionary<int, int> state)
        {
            if (state.TryGetValue(predicateId, out var currentState))
                return currentState == 1;

            state[predicateId] = 1;

            if (predicatesById.TryGetValue(predicateId, out var predicate) &&
                predicate.ParentPredicateId.HasValue &&
                predicatesById.ContainsKey(predicate.ParentPredicateId.Value) &&
                DetectPredicateCycle(predicate.ParentPredicateId.Value, predicatesById, state))
            {
                state[predicateId] = 2;
                return true;
            }

            state[predicateId] = 2;
            return false;
        }

        private static void ValidateJoinsAndDataModifications(
            SqlJoinUsageAnalysisResult analysis,
            IReadOnlyDictionary<int, SqlQueryScopeInfo> scopesById,
            ICollection<DynamicSqlGenerationDiagnostic> diagnostics)
        {
            foreach (var join in analysis.Joins)
            {
                if (join == null)
                    continue;

                if (string.IsNullOrWhiteSpace(join.TableName) ||
                    join.TableIdentifiers == null ||
                    join.ReferencedOuterAliases == null)
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.AnalysisModelInvalid,
                        "A JOIN entry has a null or missing required member.",
                        scopeId: join.ScopeId);
                }

                if (!scopesById.ContainsKey(join.ScopeId))
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.ModelReferentialIntegrity,
                        $"JOIN references missing scope {join.ScopeId}.",
                        scopeId: join.ScopeId);
                }
            }

            foreach (var modification in analysis.DataModifications)
            {
                if (modification == null)
                    continue;

                if (modification.TargetIdentifiers == null ||
                    modification.SetClauseColumns == null ||
                    string.IsNullOrWhiteSpace(modification.TargetTableName) &&
                    modification.TargetTableName != null)
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.AnalysisModelInvalid,
                        "A data-modification entry has a null or invalid required member.",
                        scopeId: modification.ScopeId);
                }

                if (!scopesById.TryGetValue(modification.ScopeId, out var scope))
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.ModelReferentialIntegrity,
                        $"Data modification references missing scope {modification.ScopeId}.",
                        scopeId: modification.ScopeId);
                    continue;
                }

                if (modification.StatementKind != SqlStatementKind.Unknown &&
                    !IsCompatibleDataModificationScope(
                        modification.StatementKind,
                        scope.QueryKind))
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.ScopeAnchorMismatch,
                        $"Data modification {modification.StatementKind} references incompatible scope {scope.ScopeId} ({scope.QueryKind}).",
                        scopeId: scope.ScopeId);
                }
            }
        }

        private static bool IsCompatibleDataModificationScope(
            SqlStatementKind statementKind,
            SqlQueryScopeKind scopeKind)
            => statementKind switch
            {
                SqlStatementKind.Update => scopeKind == SqlQueryScopeKind.Update,
                SqlStatementKind.Delete => scopeKind == SqlQueryScopeKind.Delete,
                SqlStatementKind.Merge => scopeKind == SqlQueryScopeKind.Merge,
                _ => true
            };

        private static void ValidateParameters(
            SqlJoinUsageAnalysisResult analysis,
            DynamicSqlSourceInfo source,
            IReadOnlyDictionary<int, SqlQueryScopeInfo> scopesById,
            IReadOnlyDictionary<int, SqlQueryFragmentInfo> fragmentsById,
            IReadOnlyDictionary<int, SqlPredicateInfo> predicatesById,
            int scriptLength,
            ICollection<DynamicSqlGenerationDiagnostic> diagnostics)
        {
            var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var parameter in analysis.Parameters)
            {
                if (parameter == null)
                    continue;

                if (string.IsNullOrWhiteSpace(parameter.Name) ||
                    !DynamicSqlSourceCorrespondence.IsValidSqlVariableName(parameter.Name) &&
                    !parameter.Name.StartsWith("@@", StringComparison.Ordinal))
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.AnalysisModelInvalid,
                        $"Parameter entry has invalid name '{parameter.Name ?? "<null>"}'.",
                        parameterName: parameter.Name);
                    continue;
                }

                if (!seenNames.Add(parameter.Name))
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.DuplicateDeclaration,
                        $"Analysis.Parameters contains duplicate parameter name '{parameter.Name}'.",
                        parameterName: parameter.Name);
                }

                if (parameter.Usages == null ||
                    parameter.DependentPredicateIds == null ||
                    parameter.DependentFragmentIds == null)
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.AnalysisModelInvalid,
                        $"Parameter '{parameter.Name}' has a null collection.",
                        parameterName: parameter.Name);
                    continue;
                }

                if (parameter.IsDeclared)
                {
                    if (parameter.Kind is not (SqlParameterKind.ProcedureParameter or
                        SqlParameterKind.LocalVariable or
                        SqlParameterKind.TableVariable))
                    {
                        AddRejected(
                            diagnostics,
                            DynamicSqlDiagnosticCodes.AnalysisModelInvalid,
                            $"Declared parameter '{parameter.Name}' has invalid kind {parameter.Kind}.",
                            parameterName: parameter.Name);
                    }

                    if (string.IsNullOrWhiteSpace(parameter.DataType))
                    {
                        AddRejected(
                            diagnostics,
                            DynamicSqlDiagnosticCodes.AnalysisModelInvalid,
                            $"Declared parameter '{parameter.Name}' is missing DataType metadata.",
                            parameterName: parameter.Name);
                    }

                    if (parameter.IsOutput &&
                        parameter.Kind != SqlParameterKind.ProcedureParameter)
                    {
                        AddRejected(
                            diagnostics,
                            DynamicSqlDiagnosticCodes.AnalysisModelInvalid,
                            $"Non-procedure parameter '{parameter.Name}' cannot be OUTPUT.",
                            parameterName: parameter.Name);
                    }
                }
                else if (parameter.Kind is not (SqlParameterKind.ReferenceOnly or SqlParameterKind.Unknown))
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.AnalysisModelInvalid,
                        $"Undeclared parameter '{parameter.Name}' must use ReferenceOnly kind.",
                        parameterName: parameter.Name);
                }

                foreach (var usage in parameter.Usages)
                {
                    if (usage == null)
                    {
                        AddRejected(
                            diagnostics,
                            DynamicSqlDiagnosticCodes.AnalysisModelInvalid,
                            $"Parameter '{parameter.Name}' contains a null usage.",
                            parameterName: parameter.Name);
                        continue;
                    }

                    if (!IsOffsetInBounds(usage.StartOffset, usage.FragmentLength, scriptLength))
                    {
                        AddRejected(
                            diagnostics,
                            DynamicSqlDiagnosticCodes.ModelOffsetOutOfBounds,
                            $"Parameter '{parameter.Name}' usage span [{usage.StartOffset}, {usage.FragmentLength}] is outside OriginalScript.",
                            parameterName: parameter.Name,
                            sourceOffset: usage.StartOffset);
                        continue;
                    }

                    var variableAnchors = source.AstIndex.VariableReferences
                        .Where(reference =>
                            reference.StartOffset == usage.StartOffset &&
                            reference.Length == usage.FragmentLength)
                        .ToList();

                    if (variableAnchors.Count == 0 ||
                        !variableAnchors.Any(reference =>
                            string.Equals(
                                reference.Name,
                                parameter.Name,
                                StringComparison.OrdinalIgnoreCase)))
                    {
                        AddRejected(
                            diagnostics,
                            DynamicSqlDiagnosticCodes.ParameterUsageAnchorMismatch,
                            $"Parameter '{parameter.Name}' usage at offset {usage.StartOffset} does not anchor to a matching variable reference.",
                            parameterName: parameter.Name,
                            sourceOffset: usage.StartOffset);
                    }

                    SqlQueryScopeInfo? usageScope = null;

                    if (usage.ScopeId.HasValue)
                    {
                        if (!scopesById.TryGetValue(usage.ScopeId.Value, out usageScope))
                        {
                            AddRejected(
                                diagnostics,
                                DynamicSqlDiagnosticCodes.ModelReferentialIntegrity,
                                $"Parameter '{parameter.Name}' usage references missing scope {usage.ScopeId.Value}.",
                                parameterName: parameter.Name);
                        }
                        else if (!IsSpanWithin(
                                     usage.StartOffset,
                                     usage.FragmentLength,
                                     usageScope.StartOffset,
                                     usageScope.FragmentLength))
                        {
                            AddRejected(
                                diagnostics,
                                DynamicSqlDiagnosticCodes.ParameterUsageAnchorMismatch,
                                $"Parameter '{parameter.Name}' usage lies outside scope {usageScope.ScopeId}.",
                                parameterName: parameter.Name,
                                scopeId: usageScope.ScopeId,
                                sourceOffset: usage.StartOffset);
                        }
                    }

                    SqlPredicateInfo? usagePredicate = null;

                    if (usage.PredicateId.HasValue &&
                        !predicatesById.TryGetValue(usage.PredicateId.Value, out usagePredicate))
                    {
                        AddRejected(
                            diagnostics,
                            DynamicSqlDiagnosticCodes.ModelReferentialIntegrity,
                            $"Parameter '{parameter.Name}' usage references missing predicate {usage.PredicateId.Value}.",
                            parameterName: parameter.Name,
                            predicateId: usage.PredicateId.Value);
                    }

                    SqlQueryFragmentInfo? usageFragment = null;

                    if (usage.FragmentId.HasValue &&
                        !fragmentsById.TryGetValue(usage.FragmentId.Value, out usageFragment))
                    {
                        AddRejected(
                            diagnostics,
                            DynamicSqlDiagnosticCodes.ModelReferentialIntegrity,
                            $"Parameter '{parameter.Name}' usage references missing fragment {usage.FragmentId.Value}.",
                            parameterName: parameter.Name,
                            fragmentId: usage.FragmentId.Value);
                    }

                    if (usagePredicate != null &&
                        usageFragment != null &&
                        usagePredicate.Fragment?.FragmentId != usageFragment.FragmentId)
                    {
                        AddRejected(
                            diagnostics,
                            DynamicSqlDiagnosticCodes.ModelReferentialIntegrity,
                            $"Parameter '{parameter.Name}' usage predicate and fragment IDs do not correspond.",
                            parameterName: parameter.Name,
                            predicateId: usagePredicate.PredicateId,
                            fragmentId: usageFragment.FragmentId);
                    }

                    if (usagePredicate != null &&
                        usage.ScopeId.HasValue &&
                        usagePredicate.ScopeId.HasValue &&
                        usage.ScopeId != usagePredicate.ScopeId)
                    {
                        AddRejected(
                            diagnostics,
                            DynamicSqlDiagnosticCodes.ModelReferentialIntegrity,
                            $"Parameter '{parameter.Name}' usage scope does not match predicate scope.",
                            parameterName: parameter.Name);
                    }

                    if (usageFragment != null &&
                        !IsSpanWithin(
                            usage.StartOffset,
                            usage.FragmentLength,
                            usageFragment.StartOffset,
                            usageFragment.FragmentLength))
                    {
                        AddRejected(
                            diagnostics,
                            DynamicSqlDiagnosticCodes.ParameterUsageAnchorMismatch,
                            $"Parameter '{parameter.Name}' usage lies outside fragment {usageFragment.FragmentId}.",
                            parameterName: parameter.Name,
                            fragmentId: usageFragment.FragmentId,
                            sourceOffset: usage.StartOffset);
                    }
                }

                foreach (var predicateId in parameter.DependentPredicateIds)
                {
                    if (!predicatesById.ContainsKey(predicateId))
                    {
                        AddRejected(
                            diagnostics,
                            DynamicSqlDiagnosticCodes.ModelReferentialIntegrity,
                            $"Parameter '{parameter.Name}' references missing dependent predicate {predicateId}.",
                            parameterName: parameter.Name,
                            predicateId: predicateId);
                    }
                }

                foreach (var fragmentId in parameter.DependentFragmentIds)
                {
                    if (!fragmentsById.ContainsKey(fragmentId))
                    {
                        AddRejected(
                            diagnostics,
                            DynamicSqlDiagnosticCodes.ModelReferentialIntegrity,
                            $"Parameter '{parameter.Name}' references missing dependent fragment {fragmentId}.",
                            parameterName: parameter.Name,
                            fragmentId: fragmentId);
                    }
                }
            }
        }

        private static void ValidateDeclarationsAgainstAst(
            SqlJoinUsageAnalysisResult analysis,
            DynamicSqlSourceInfo source,
            ICollection<DynamicSqlGenerationDiagnostic> diagnostics)
        {
            var declaredModelParameters =
                new Dictionary<string, SqlParameterAnalysisInfo>(
                    StringComparer.OrdinalIgnoreCase);

            foreach (var parameter in analysis.Parameters)
            {
                if (parameter == null ||
                    !parameter.IsDeclared ||
                    string.IsNullOrWhiteSpace(parameter.Name))
                {
                    continue;
                }

                if (!declaredModelParameters.ContainsKey(parameter.Name))
                    declaredModelParameters[parameter.Name] = parameter;
            }

            var astProcedureParameters = source.ProcedureParameters;
            var procedureParameterNames = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);
            var duplicateProcedureParameterNames = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);

            foreach (var parameter in astProcedureParameters)
            {
                var name = parameter.VariableName?.Value;

                if (string.IsNullOrWhiteSpace(name))
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.ParameterMetadataMismatch,
                        "A procedure parameter has no name.");
                    continue;
                }

                if (!procedureParameterNames.Add(name))
                {
                    // Source-level duplicate declarations are a Section 8A
                    // eligibility gate (reported by the full-source scanner),
                    // not a request/model corruption rejection.
                    duplicateProcedureParameterNames.Add(name);
                }
            }

            foreach (var procedureParameter in astProcedureParameters)
            {
                var name = procedureParameter.VariableName?.Value;

                if (string.IsNullOrWhiteSpace(name) ||
                    duplicateProcedureParameterNames.Contains(name))
                {
                    continue;
                }

                if (!declaredModelParameters.TryGetValue(name, out var modelParameter))
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.ParameterMetadataMismatch,
                        $"Procedure parameter '{name}' is missing from Analysis.Parameters.",
                        parameterName: name);
                    continue;
                }

                if (modelParameter.Kind != SqlParameterKind.ProcedureParameter)
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.ParameterMetadataMismatch,
                        $"Procedure parameter '{name}' has model kind {modelParameter.Kind}.",
                        parameterName: name);
                    continue;
                }

                ValidateParameterMetadata(
                    modelParameter,
                    procedureParameter,
                    name,
                    diagnostics);
            }

            var modelProcedureParameters = analysis.Parameters
                .Where(p => p != null &&
                            p.IsDeclared &&
                            p.Kind == SqlParameterKind.ProcedureParameter)
                .ToList();

            foreach (var modelParameter in modelProcedureParameters)
            {
                if (!procedureParameterNames.Contains(modelParameter.Name))
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.DeclarationCorrespondence,
                        $"Model procedure parameter '{modelParameter.Name}' does not correspond to a procedure parameter declaration in OriginalScript.",
                        parameterName: modelParameter.Name);
                }
            }

            var astBodyDeclarations = source.AstIndex.BodyDeclarations;
            var seenBodyNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var declaration in astBodyDeclarations)
            {
                if (!seenBodyNames.Add(declaration.Name) ||
                    procedureParameterNames.Contains(declaration.Name))
                {
                    // Duplicate declarations or a local/table variable that
                    // conflicts with a procedure parameter are Section 8A
                    // hard gates handled by the full-source scanner.
                    continue;
                }

                if (!declaredModelParameters.TryGetValue(declaration.Name, out var modelParameter))
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.DeclarationCorrespondence,
                        $"Body declaration '{declaration.Name}' is missing from Analysis.Parameters.",
                        parameterName: declaration.Name,
                        sourceOffset: declaration.StartOffset);
                    continue;
                }

                if (modelParameter.Kind != declaration.Kind)
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.ParameterMetadataMismatch,
                        $"Body declaration '{declaration.Name}' has kind {declaration.Kind}, but the model reports {modelParameter.Kind}.",
                        parameterName: declaration.Name,
                        sourceOffset: declaration.StartOffset);
                    continue;
                }

                if (declaration.Kind == SqlParameterKind.TableVariable)
                {
                    if (!string.Equals(modelParameter.DataType, "TABLE", StringComparison.OrdinalIgnoreCase) ||
                        modelParameter.Length.HasValue ||
                        modelParameter.IsMaxLength ||
                        modelParameter.Precision.HasValue ||
                        modelParameter.Scale.HasValue ||
                        modelParameter.IsOutput)
                    {
                        AddRejected(
                            diagnostics,
                            DynamicSqlDiagnosticCodes.ParameterMetadataMismatch,
                            $"Table variable '{declaration.Name}' metadata does not match the source declaration.",
                            parameterName: declaration.Name,
                            sourceOffset: declaration.StartOffset);
                    }
                }
                else if (declaration.DataTypeText != null)
                {
                    if (!TypeTextMatchesCanonical(
                            modelParameter.DataType,
                            declaration.DataTypeText))
                    {
                        AddRejected(
                            diagnostics,
                            DynamicSqlDiagnosticCodes.ParameterMetadataMismatch,
                            $"Body declaration '{declaration.Name}' data type metadata does not match the source declaration.",
                            parameterName: declaration.Name,
                            sourceOffset: declaration.StartOffset);
                    }

                    if (modelParameter.IsOutput)
                    {
                        AddRejected(
                            diagnostics,
                            DynamicSqlDiagnosticCodes.ParameterMetadataMismatch,
                            $"Body declaration '{declaration.Name}' cannot be OUTPUT.",
                            parameterName: declaration.Name,
                            sourceOffset: declaration.StartOffset);
                    }
                }
            }

            var modelBodyDeclarations = analysis.Parameters
                .Where(p => p != null &&
                            p.IsDeclared &&
                            p.Kind is SqlParameterKind.LocalVariable or SqlParameterKind.TableVariable)
                .ToList();

            foreach (var modelParameter in modelBodyDeclarations)
            {
                if (!seenBodyNames.Contains(modelParameter.Name))
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.DeclarationCorrespondence,
                        $"Model body declaration '{modelParameter.Name}' does not correspond to a declaration in the procedure body.",
                        parameterName: modelParameter.Name);
                }
            }

            foreach (var modelReferenceOnly in analysis.Parameters
                         .Where(p => p != null && !p.IsDeclared))
            {
                var hasReference = source.AstIndex.VariableReferences.Any(reference =>
                    string.Equals(
                        reference.Name,
                        modelReferenceOnly.Name,
                        StringComparison.OrdinalIgnoreCase));

                if (!hasReference)
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.DeclarationCorrespondence,
                        $"Model reference-only parameter '{modelReferenceOnly.Name}' has no corresponding variable reference in OriginalScript.",
                        parameterName: modelReferenceOnly.Name);
                }
            }
        }

        private static void ValidateParameterMetadata(
            SqlParameterAnalysisInfo modelParameter,
            ProcedureParameter astParameter,
            string name,
            ICollection<DynamicSqlGenerationDiagnostic> diagnostics)
        {
            var astType = astParameter.DataType;

            if (astType == null)
            {
                AddRejected(
                    diagnostics,
                    DynamicSqlDiagnosticCodes.ParameterMetadataMismatch,
                    $"Procedure parameter '{name}' has no parsed data type.",
                    parameterName: name);
                return;
            }

            var canonicalAstType =
                DynamicSqlSourceCorrespondence.GenerateFragmentText(astType);

            if (!TypeTextMatchesCanonical(modelParameter.DataType, canonicalAstType))
            {
                AddRejected(
                    diagnostics,
                    DynamicSqlDiagnosticCodes.ParameterMetadataMismatch,
                    $"Procedure parameter '{name}' data type metadata does not match the parsed header type '{canonicalAstType}'.",
                    parameterName: name);
            }

            var expectedMetadata = ExtractTypeMetadata(astType);

            if (modelParameter.Length != expectedMetadata.Length ||
                modelParameter.IsMaxLength != expectedMetadata.IsMaxLength ||
                modelParameter.Precision != expectedMetadata.Precision ||
                modelParameter.Scale != expectedMetadata.Scale)
            {
                AddRejected(
                    diagnostics,
                    DynamicSqlDiagnosticCodes.ParameterMetadataMismatch,
                    $"Procedure parameter '{name}' length/MAX/precision/scale metadata does not match the parsed header type.",
                    parameterName: name);
            }

            var astIsOutput =
                astParameter.Modifier == ParameterModifier.Output;

            if (modelParameter.IsOutput != astIsOutput)
            {
                AddRejected(
                    diagnostics,
                    DynamicSqlDiagnosticCodes.ParameterMetadataMismatch,
                    $"Procedure parameter '{name}' OUTPUT metadata does not match the parsed header.",
                    parameterName: name);
            }

            var astNullable = astParameter.Nullable?.Nullable;

            if (modelParameter.IsNullable != astNullable)
            {
                AddRejected(
                    diagnostics,
                    DynamicSqlDiagnosticCodes.ParameterMetadataMismatch,
                    $"Procedure parameter '{name}' nullability metadata does not match the parsed header.",
                    parameterName: name);
            }

            var astDefault = astParameter.Value == null
                ? null
                : DynamicSqlSourceCorrespondence.GenerateFragmentText(
                    astParameter.Value);

            if (!string.Equals(
                    modelParameter.DefaultValue?.Trim(),
                    astDefault?.Trim(),
                    StringComparison.Ordinal))
            {
                AddRejected(
                    diagnostics,
                    DynamicSqlDiagnosticCodes.ParameterMetadataMismatch,
                    $"Procedure parameter '{name}' default-value metadata does not match the parsed header.",
                    parameterName: name);
            }
        }

        private static bool TypeTextMatchesCanonical(
            string? modelTypeText,
            string canonicalTypeText)
        {
            if (string.IsNullOrWhiteSpace(modelTypeText))
                return false;

            if (string.Equals(
                    modelTypeText.Trim(),
                    canonicalTypeText,
                    StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (!DynamicSqlSourceCorrespondence.TryParseProcedureTypeSnippet(
                    modelTypeText,
                    out var parsedType,
                    out _) ||
                parsedType == null)
            {
                return false;
            }

            var canonicalModelType =
                DynamicSqlSourceCorrespondence.GenerateFragmentText(parsedType);

            return string.Equals(
                canonicalModelType,
                canonicalTypeText,
                StringComparison.OrdinalIgnoreCase);
        }

        private static TypeMetadata ExtractTypeMetadata(DataTypeReference dataType)
        {
            if (dataType is not ParameterizedDataTypeReference parameterized ||
                parameterized.Parameters == null ||
                parameterized.Parameters.Count == 0)
            {
                return new TypeMetadata(null, false, null, null);
            }

            var values = parameterized.Parameters
                .Select(literal => literal.Value ?? string.Empty)
                .ToList();

            var typeName = dataType.Name?.BaseIdentifier?.Value?.ToLowerInvariant()
                ?? string.Empty;

            var firstIsMax =
                parameterized.Parameters[0] is MaxLiteral ||
                string.Equals(values[0], "MAX", StringComparison.OrdinalIgnoreCase);

            var firstValue = ParseInteger(values[0]);

            switch (typeName)
            {
                case "decimal":
                case "dec":
                case "numeric":
                    {
                        int? scale = null;
                        if (values.Count > 1)
                            scale = ParseInteger(values[1]);

                        return new TypeMetadata(
                            null,
                            false,
                            firstValue,
                            scale);
                    }

                case "float":
                case "datetime2":
                case "datetimeoffset":
                case "time":
                    return new TypeMetadata(null, false, firstValue, null);

                default:
                    if (firstIsMax)
                        return new TypeMetadata(-1, true, null, null);

                    return new TypeMetadata(firstValue, false, null, null);
            }
        }

        private static int? ParseInteger(string value)
            => int.TryParse(
                value,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var parsed)
                ? parsed
                : null;

        private static bool IsOffsetInBounds(int start, int length, int scriptLength)
            => start >= 0 &&
               length > 0 &&
               start <= scriptLength &&
               length <= scriptLength - start;

        private static bool IsSpanWithin(
            int innerStart,
            int innerLength,
            int outerStart,
            int outerLength)
            => innerStart >= outerStart &&
               innerStart + innerLength <= outerStart + outerLength;

        private static bool IsContained(SqlQueryScopeInfo child, SqlQueryScopeInfo parent)
            => IsSpanWithin(
                child.StartOffset,
                child.FragmentLength,
                parent.StartOffset,
                parent.FragmentLength);

        private static bool IsRejection(DynamicSqlGenerationDiagnostic diagnostic)
            => diagnostic.Severity == DynamicSqlDiagnosticSeverity.Error &&
               !diagnostic.RequiresManualReview;

        private static void AddRejected(
            ICollection<DynamicSqlGenerationDiagnostic> diagnostics,
            string code,
            string message,
            int? scopeId = null,
            int? predicateId = null,
            int? fragmentId = null,
            string? parameterName = null,
            int? sourceOffset = null,
            string? constructName = null)
        {
            diagnostics.Add(new DynamicSqlGenerationDiagnostic
            {
                Code = code,
                Kind = DynamicSqlDiagnosticKind.Validation,
                Severity = DynamicSqlDiagnosticSeverity.Error,
                Message = message,
                ScopeId = scopeId,
                PredicateId = predicateId,
                FragmentId = fragmentId,
                ParameterName = parameterName,
                SourceOffset = sourceOffset,
                ConstructName = constructName,
                RequiresManualReview = false
            });
        }

        private readonly record struct TypeMetadata(
            int? Length,
            bool IsMaxLength,
            int? Precision,
            int? Scale);
    }
}
