using System.Globalization;
using GenerateDynamicSql.Models.DynamicSql;
using GenerateDynamicSql.Models.Join;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace GenerateDynamicSql.Generation.DynamicSql
{
    internal sealed class DynamicSqlProcedureParameterScan
    {
        public required string Name { get; init; }

        public required string DataTypeText { get; init; }

        public required bool IsOutput { get; init; }

        public required bool IsSupportedScalar { get; init; }

        public required string? UnsupportedReason { get; init; }

        public int? Length { get; init; }

        public bool IsMaxLength { get; init; }

        public int? Precision { get; init; }

        public int? Scale { get; init; }
    }

    internal sealed class DynamicSqlBodyDeclarationScan
    {
        public required string Name { get; init; }

        public required SqlParameterKind Kind { get; init; }

        public required string? DataTypeText { get; init; }

        public required int StartOffset { get; init; }

        public required bool IsCursorVariable { get; init; }
    }

    internal sealed class DynamicSqlVariableReferenceScan
    {
        public required string Name { get; init; }

        public required int StartOffset { get; init; }

        public required int Length { get; init; }
    }

    internal sealed class DynamicSqlScanResult
    {
        public required IReadOnlyList<DynamicSqlProcedureParameterScan> ProcedureParameters { get; init; }

        public required IReadOnlyList<DynamicSqlBodyDeclarationScan> BodyDeclarations { get; init; }

        public required IReadOnlyList<DynamicSqlVariableReferenceScan> VariableReferences { get; init; }

        public required IReadOnlySet<string> AllDiscoveredNames { get; init; }

        public required IReadOnlyList<DynamicSqlGenerationDiagnostic> Diagnostics { get; init; }

        public required bool RequiresCallerPermissionAcknowledgement { get; init; }

        public required bool HasSchemaObjectReferences { get; init; }

        public required bool HasBlockingDiagnostics { get; init; }
    }

    /// <summary>
    /// Performs the mandatory full-source AST scope-sensitivity and
    /// variable-closure scan from Section 8A. The scan is fail-closed: any
    /// construct not in the verified preservation inventory produces a
    /// manual-review gate, and known scope-induced semantic changes are never
    /// downgraded to warnings.
    /// </summary>
    internal sealed class DynamicSqlScopeSensitivityScanner
    {
        private static readonly HashSet<string> ScopeFunctionNames =
            new(StringComparer.OrdinalIgnoreCase)
            {
                "SCOPE_IDENTITY",
                "XACT_STATE",
                "CURSOR_STATUS",
                "CONTEXT_INFO",
                "SESSION_CONTEXT",
                "ORIGINAL_LOGIN",
                "SUSER_SNAME",
                "USER_NAME",
                "HAS_PERMS_BY_NAME",
                "ERROR_MESSAGE",
                "ERROR_NUMBER",
                "ERROR_SEVERITY",
                "ERROR_STATE"
            };

        private static readonly HashSet<string> ModuleIdentityFunctionNames =
            new(StringComparer.OrdinalIgnoreCase)
            {
                "ERROR_PROCEDURE",
                "ERROR_LINE"
            };

        public DynamicSqlScanResult Scan(
            DynamicSqlSourceInfo source)
        {
            var diagnostics = new List<DynamicSqlGenerationDiagnostic>();
            var parameters = new List<DynamicSqlProcedureParameterScan>();
            var parameterNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var parameter in source.ProcedureParameters)
            {
                var name = parameter.VariableName?.Value;

                if (string.IsNullOrWhiteSpace(name))
                {
                    AddGate(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.ProcedureMetadataInvalid,
                        "A procedure parameter has no name.",
                        parameter,
                        constructName: "ProcedureParameter",
                        kind: DynamicSqlDiagnosticKind.Validation);
                    continue;
                }

                parameters.Add(BuildParameterScan(
                    parameter,
                    name,
                    diagnostics));

                if (!parameterNames.Add(name))
                {
                    AddGate(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.DuplicateDeclaration,
                        $"Procedure parameter '{name}' is declared more than once.",
                        parameter,
                        constructName: "ProcedureParameter",
                        parameterName: name,
                        kind: DynamicSqlDiagnosticKind.ParameterSafety);
                }
            }

            ScanProcedureHeader(source.Procedure, diagnostics);

            var context = new BodyScanContext(
                source.OriginalScript,
                parameters,
                source.BodyStatements,
                diagnostics);

            context.Scan();

            return context.BuildResult(diagnostics, parameters);
        }

        public DynamicSqlScanResult ScanInner(
            string bodyText,
            IReadOnlyList<DynamicSqlProcedureParameterScan> procedureParameters)
        {
            var diagnostics = new List<DynamicSqlGenerationDiagnostic>();
            var fragment = DynamicSqlSourceCorrespondence.ParseSql(
                bodyText,
                out var parseErrors);

            if (parseErrors.Count != 0)
            {
                AddGate(
                    diagnostics,
                    DynamicSqlDiagnosticCodes.InnerSqlValidationFailure,
                    "The embedded dynamic SQL could not be reparsed: " +
                    DynamicSqlSourceCorrespondence.FormatParseErrors(parseErrors),
                    sourceOffset: parseErrors[0].Offset,
                    constructName: "InnerSql",
                    kind: DynamicSqlDiagnosticKind.OutputValidation);
            }

            var statements = new List<TSqlStatement>();

            if (fragment is TSqlScript script)
            {
                statements.AddRange(
                    script.Batches.SelectMany(batch => batch.Statements));
            }
            else if (fragment != null)
            {
                AddGate(
                    diagnostics,
                    DynamicSqlDiagnosticCodes.InnerSqlValidationFailure,
                    "The embedded dynamic SQL did not parse as a T-SQL script.",
                    constructName: "InnerSql",
                    kind: DynamicSqlDiagnosticKind.OutputValidation);
            }

            var parameterList = procedureParameters.ToList();
            var context = new BodyScanContext(
                bodyText,
                parameterList,
                statements,
                diagnostics);

            context.Scan();

            return context.BuildResult(diagnostics, parameterList);
        }

        private static DynamicSqlProcedureParameterScan BuildParameterScan(
            ProcedureParameter parameter,
            string name,
            ICollection<DynamicSqlGenerationDiagnostic> diagnostics)
        {
            var isOutput = parameter.Modifier == ParameterModifier.Output;
            var dataType = parameter.DataType;
            var typeText = dataType == null
                ? string.Empty
                : DynamicSqlSourceCorrespondence.GenerateFragmentText(dataType);

            var unsupportedReason = GetUnsupportedParameterReason(
                parameter,
                dataType);

            if (unsupportedReason != null)
            {
                AddGate(
                    diagnostics,
                    DynamicSqlDiagnosticCodes.UnsupportedParameterType,
                    $"Procedure parameter '{name}' is not a supported scalar transfer type: {unsupportedReason}",
                    parameter,
                    constructName: dataType?.GetType().Name ?? "ProcedureParameter",
                    parameterName: name,
                    kind: DynamicSqlDiagnosticKind.ParameterSafety);
            }

            var metadata = ExtractTypeMetadata(dataType);

            return new DynamicSqlProcedureParameterScan
            {
                Name = name,
                DataTypeText = typeText,
                IsOutput = isOutput,
                IsSupportedScalar = unsupportedReason == null,
                UnsupportedReason = unsupportedReason,
                Length = metadata.Length,
                IsMaxLength = metadata.IsMaxLength,
                Precision = metadata.Precision,
                Scale = metadata.Scale
            };
        }

        private static string? GetUnsupportedParameterReason(
            ProcedureParameter parameter,
            DataTypeReference? dataType)
        {
            if (parameter.Modifier == ParameterModifier.ReadOnly)
                return "READONLY/table-valued parameter metadata is not supported.";

            if (parameter.Modifier != ParameterModifier.None &&
                parameter.Modifier != ParameterModifier.Output)
            {
                return $"parameter modifier '{parameter.Modifier}' is not supported.";
            }

            if (parameter.IsVarying)
                return "VARYING cursor parameters are not supported.";

            switch (dataType)
            {
                case null:
                    return "the parameter has no parsed data type.";

                case XmlDataTypeReference:
                    return null;

                case SqlDataTypeReference sqlType:
                    if (sqlType.SqlDataTypeOption == SqlDataTypeOption.Cursor)
                        return "cursor parameters are not supported.";

                    if (sqlType.SqlDataTypeOption == SqlDataTypeOption.Table)
                        return "table/table-valued parameters are not supported.";

                    if (sqlType.SqlDataTypeOption == SqlDataTypeOption.None)
                        return "the built-in scalar type could not be identified.";

                    if (sqlType.SqlDataTypeOption == SqlDataTypeOption.Vector)
                        return "vector parameters are not in the verified scalar inventory.";

                    return null;

                case UserDataTypeReference userType:
                    var identifiers = userType.Name?.Identifiers;
                    if (identifiers != null &&
                        identifiers.Count == 1 &&
                        string.Equals(
                            identifiers[0].Value,
                            "sysname",
                            StringComparison.OrdinalIgnoreCase))
                    {
                        return null;
                    }

                    return "user-defined alias, CLR, or table types cannot be proven scalar from the source/model metadata.";

                default:
                    return $"data type node '{dataType.GetType().Name}' is not in the verified scalar inventory.";
            }
        }

        private static void ScanProcedureHeader(
            ProcedureStatementBody procedure,
            ICollection<DynamicSqlGenerationDiagnostic> diagnostics)
        {
            if (procedure.IsForReplication)
            {
                AddGate(
                    diagnostics,
                    DynamicSqlDiagnosticCodes.UnrecognizedConstruct,
                    "Procedure option FOR REPLICATION is not in the verified preservation inventory.",
                    procedure,
                    constructName: "FOR REPLICATION",
                    kind: DynamicSqlDiagnosticKind.UnsupportedConstruct);
            }

            if (procedure.MethodSpecifier != null)
            {
                AddGate(
                    diagnostics,
                    DynamicSqlDiagnosticCodes.UnrecognizedConstruct,
                    "CLR procedure method bodies are not supported by preservation-only dynamic SQL generation.",
                    procedure,
                    constructName: "MethodSpecifier",
                    kind: DynamicSqlDiagnosticKind.UnsupportedConstruct);
            }

            if (procedure.Options == null)
                return;

            foreach (var option in procedure.Options)
            {
                if (option.OptionKind == ProcedureOptionKind.ExecuteAs)
                {
                    AddWarning(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.HeaderExecuteAsPreserved,
                        "The procedure header WITH EXECUTE AS clause is preserved verbatim; dynamic SQL permission/execution-context behavior remains subject to the caller-permission precondition.",
                        option,
                        constructName: "EXECUTE AS");
                    continue;
                }

                if (option.OptionKind == ProcedureOptionKind.NativeCompilation)
                {
                    AddGate(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.UnrecognizedConstruct,
                        "Natively compiled procedure option is not supported by preservation-only dynamic SQL generation.",
                        option,
                        constructName: "NATIVE_COMPILATION",
                        kind: DynamicSqlDiagnosticKind.UnsupportedConstruct);
                }
                else if (option.OptionKind == ProcedureOptionKind.SchemaBinding)
                {
                    AddGate(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.UnrecognizedConstruct,
                        "SCHEMABINDING changes dependency and schema-protection semantics when the body moves into dynamic SQL.",
                        option,
                        constructName: "SCHEMABINDING",
                        kind: DynamicSqlDiagnosticKind.UnsupportedConstruct);
                }
            }
        }

        private static TypeMetadata ExtractTypeMetadata(DataTypeReference? dataType)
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
                    return new TypeMetadata(
                        null,
                        false,
                        firstValue,
                        values.Count > 1 ? ParseInteger(values[1]) : null);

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

        private static void AddGate(
            ICollection<DynamicSqlGenerationDiagnostic> diagnostics,
            string code,
            string message,
            TSqlFragment? fragment,
            string? constructName = null,
            string? parameterName = null,
            DynamicSqlDiagnosticKind kind = DynamicSqlDiagnosticKind.ManualReview)
        {
            diagnostics.Add(new DynamicSqlGenerationDiagnostic
            {
                Code = code,
                Kind = kind,
                Severity = DynamicSqlDiagnosticSeverity.Error,
                Message = message,
                SourceOffset = fragment?.StartOffset,
                ParameterName = parameterName,
                ConstructName = constructName,
                RequiresManualReview = true
            });
        }

        private static void AddGate(
            ICollection<DynamicSqlGenerationDiagnostic> diagnostics,
            string code,
            string message,
            int? sourceOffset = null,
            string? constructName = null,
            string? parameterName = null,
            DynamicSqlDiagnosticKind kind = DynamicSqlDiagnosticKind.ManualReview)
        {
            diagnostics.Add(new DynamicSqlGenerationDiagnostic
            {
                Code = code,
                Kind = kind,
                Severity = DynamicSqlDiagnosticSeverity.Error,
                Message = message,
                SourceOffset = sourceOffset,
                ParameterName = parameterName,
                ConstructName = constructName,
                RequiresManualReview = true
            });
        }

        private static void AddWarning(
            ICollection<DynamicSqlGenerationDiagnostic> diagnostics,
            string code,
            string message,
            TSqlFragment? fragment,
            string? constructName = null,
            string? parameterName = null)
        {
            diagnostics.Add(new DynamicSqlGenerationDiagnostic
            {
                Code = code,
                Kind = DynamicSqlDiagnosticKind.Eligibility,
                Severity = DynamicSqlDiagnosticSeverity.Warning,
                Message = message,
                SourceOffset = fragment?.StartOffset,
                ParameterName = parameterName,
                ConstructName = constructName,
                RequiresManualReview = false
            });
        }

        private readonly record struct TypeMetadata(
            int? Length,
            bool IsMaxLength,
            int? Precision,
            int? Scale);

        private readonly record struct Span(int Start, int End);

        private sealed class BodyScanContext
        {
            private readonly string _scriptText;
            private readonly IReadOnlyList<DynamicSqlProcedureParameterScan> _procedureParameters;
            private readonly HashSet<string> _procedureParameterNames;
            private readonly IReadOnlyList<TSqlStatement> _bodyStatements;
            private readonly ICollection<DynamicSqlGenerationDiagnostic> _diagnostics;
            private readonly List<DynamicSqlBodyDeclarationScan> _bodyDeclarations = new();
            private readonly List<DynamicSqlVariableReferenceScan> _variableReferences = new();
            private readonly HashSet<string> _declaredNames =
                new(StringComparer.OrdinalIgnoreCase);
            private readonly HashSet<string> _allNames =
                new(StringComparer.OrdinalIgnoreCase);
            private readonly HashSet<string> _tempTableNames =
                new(StringComparer.OrdinalIgnoreCase);
            private readonly HashSet<string> _createdTempTables =
                new(StringComparer.OrdinalIgnoreCase);
            private readonly HashSet<string> _tempTableReferences =
                new(StringComparer.OrdinalIgnoreCase);
            private readonly HashSet<VariableReference> _executeParameterTargets = new();
            private readonly List<Span> _entrySpans = new();
            private bool _hasSchemaObjectReferences;
            private bool _requiresPermissions;

            public BodyScanContext(
                string scriptText,
                IReadOnlyList<DynamicSqlProcedureParameterScan> procedureParameters,
                IReadOnlyList<TSqlStatement> bodyStatements,
                ICollection<DynamicSqlGenerationDiagnostic> diagnostics)
            {
                _scriptText = scriptText;
                _procedureParameters = procedureParameters;
                _procedureParameterNames = new HashSet<string>(
                    procedureParameters.Select(p => p.Name),
                    StringComparer.OrdinalIgnoreCase);
                _bodyStatements = bodyStatements;
                _diagnostics = diagnostics;

                foreach (var parameter in procedureParameters)
                {
                    _declaredNames.Add(parameter.Name);
                    _allNames.Add(parameter.Name);
                }

                CollectExecuteParameterTargets(_bodyStatements);
                BuildEntrySpans(_bodyStatements, _entrySpans);
            }

            private void CollectExecuteParameterTargets(
                IEnumerable<TSqlStatement> statements)
            {
                var collector = new ExecuteParameterTargetCollector(
                    _executeParameterTargets);

                foreach (var statement in statements)
                    statement.Accept(collector);
            }

            private sealed class ExecuteParameterTargetCollector : TSqlFragmentVisitor
            {
                private readonly HashSet<VariableReference> _targets;

                public ExecuteParameterTargetCollector(
                    HashSet<VariableReference> targets)
                {
                    _targets = targets;
                }

                public override void Visit(TSqlFragment node)
                {
                    if (node is ExecuteParameter parameter &&
                        parameter.Variable != null)
                    {
                        _targets.Add(parameter.Variable);
                    }

                    base.Visit(node);
                }
            }

            public void Scan()
            {
                foreach (var statement in _bodyStatements)
                {
                    statement.Accept(new Visitor(this));
                }

                ValidateClosure();
                ValidateTemporaryTableScopes();
            }

            public DynamicSqlScanResult BuildResult(
                IReadOnlyList<DynamicSqlGenerationDiagnostic> diagnostics,
                IReadOnlyList<DynamicSqlProcedureParameterScan> parameters)
            {
                return new DynamicSqlScanResult
                {
                    ProcedureParameters = parameters,
                    BodyDeclarations = _bodyDeclarations,
                    VariableReferences = _variableReferences,
                    AllDiscoveredNames = _allNames,
                    Diagnostics = diagnostics,
                    RequiresCallerPermissionAcknowledgement = _requiresPermissions,
                    HasSchemaObjectReferences = _hasSchemaObjectReferences,
                    HasBlockingDiagnostics = diagnostics.Any(d =>
                        d.RequiresManualReview ||
                        d.Severity == DynamicSqlDiagnosticSeverity.Error)
                };
            }

            private void ValidateClosure()
            {
                var reported = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var reference in _variableReferences)
                {
                    if (_declaredNames.Contains(reference.Name))
                        continue;

                    if (!reported.Add(reference.Name))
                        continue;

                    AddGate(
                        _diagnostics,
                        DynamicSqlDiagnosticCodes.UnresolvedVariable,
                        $"Variable '{reference.Name}' is referenced in the procedure body but is neither a procedure parameter nor declared inside the body. The dynamic batch cannot access outer-batch variables.",
                        sourceOffset: reference.StartOffset,
                        constructName: "VariableReference",
                        parameterName: reference.Name,
                        kind: DynamicSqlDiagnosticKind.ParameterSafety);
                }
            }

            private void ValidateTemporaryTableScopes()
            {
                foreach (var name in _tempTableReferences
                             .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                             .ThenBy(n => n, StringComparer.Ordinal))
                {
                    if (string.Equals(name, "#", StringComparison.Ordinal) ||
                        name.StartsWith("##", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (_createdTempTables.Contains(name))
                        continue;

                    AddGate(
                        _diagnostics,
                        DynamicSqlDiagnosticCodes.UnrecognizedConstruct,
                        $"Local temporary table '{name}' is referenced inside the procedure body but is not created inside the body; out-of-body temporary-object scope cannot be preserved by the whole-body invariant.",
                        sourceOffset: null,
                        constructName: "TemporaryTableExternalReference",
                        parameterName: name,
                        kind: DynamicSqlDiagnosticKind.ManualReview);
                }
            }

            private void HandleVariableReference(VariableReference reference)
            {
                var name = reference.Name;
                if (string.IsNullOrWhiteSpace(name))
                    return;

                // ExecuteParameter.Variable is the target parameter name of a
                // nested EXEC/sp_executesql call, not a reference to an outer
                // variable. Record the name for collision checks but exclude
                // it from closure requirements.
                if (_executeParameterTargets.Contains(reference))
                {
                    _allNames.Add(name);
                    return;
                }

                _variableReferences.Add(new DynamicSqlVariableReferenceScan
                {
                    Name = name,
                    StartOffset = reference.StartOffset,
                    Length = reference.FragmentLength
                });
                _allNames.Add(name);
            }

            private void HandleDeclaration(DeclareVariableElement declaration)
            {
                var name = declaration.VariableName?.Value;
                if (string.IsNullOrWhiteSpace(name))
                    return;

                var isCursor = IsCursorDataType(declaration.DataType);
                var typeText = declaration.DataType == null
                    ? null
                    : DynamicSqlSourceCorrespondence.GenerateFragmentText(
                        declaration.DataType);

                _bodyDeclarations.Add(new DynamicSqlBodyDeclarationScan
                {
                    Name = name,
                    Kind = SqlParameterKind.LocalVariable,
                    DataTypeText = typeText,
                    StartOffset = declaration.StartOffset,
                    IsCursorVariable = isCursor
                });
                _allNames.Add(name);

                if (!_declaredNames.Add(name))
                {
                    AddGate(
                        _diagnostics,
                        DynamicSqlDiagnosticCodes.DuplicateDeclaration,
                        $"Variable '{name}' is declared more than once or conflicts with a procedure parameter.",
                        declaration,
                        constructName: "DECLARE",
                        parameterName: name,
                        kind: DynamicSqlDiagnosticKind.ParameterSafety);
                }

                if (isCursor)
                {
                    AddWarning(
                        _diagnostics,
                        DynamicSqlDiagnosticCodes.LocalCursorPreserved,
                        $"Cursor variable '{name}' is kept wholly inside the dynamic batch; cursor visibility is preserved only under the whole-body invariant.",
                        declaration,
                        constructName: "CURSOR",
                        parameterName: name);
                }
            }

            private void HandleTableVariableDeclaration(
                DeclareTableVariableStatement statement)
            {
                var body = statement.Body;
                var name = body?.VariableName?.Value;
                if (string.IsNullOrWhiteSpace(name))
                    return;

                _bodyDeclarations.Add(new DynamicSqlBodyDeclarationScan
                {
                    Name = name,
                    Kind = SqlParameterKind.TableVariable,
                    DataTypeText = "TABLE",
                    StartOffset = body!.StartOffset,
                    IsCursorVariable = false
                });
                _allNames.Add(name);

                if (!_declaredNames.Add(name))
                {
                    AddGate(
                        _diagnostics,
                        DynamicSqlDiagnosticCodes.DuplicateDeclaration,
                        $"Table variable '{name}' is declared more than once or conflicts with another declaration.",
                        body,
                        constructName: "DECLARE TABLE",
                        parameterName: name,
                        kind: DynamicSqlDiagnosticKind.ParameterSafety);
                }

                AddWarning(
                    _diagnostics,
                    DynamicSqlDiagnosticCodes.TableVariablePreserved,
                    $"Table variable '{name}' stays wholly inside the dynamic batch and is never bound as a scalar sp_executesql parameter; table-variable scope is preserved only under the whole-body invariant.",
                    body,
                    constructName: "TableVariable",
                    parameterName: name);
            }

            private void HandleGlobalVariable(GlobalVariableExpression variable)
            {
                var name = variable.Name;
                var upper = name?.ToUpperInvariant() ?? string.Empty;
                _allNames.Add(name ?? string.Empty);

                switch (upper)
                {
                    case "@@PROCID":
                    case "@@NESTLEVEL":
                        AddGate(
                            _diagnostics,
                            DynamicSqlDiagnosticCodes.ModuleIdentity,
                            $"'{name}' depends on module identity or nesting level, which changes inside a sys.sp_executesql batch.",
                            variable,
                            constructName: name);
                        break;

                    case "@@ROWCOUNT":
                    case "@@ERROR":
                        if (IsEntryReaching(variable.StartOffset))
                        {
                            AddGate(
                                _diagnostics,
                                DynamicSqlDiagnosticCodes.EntryReachingRowCountOrError,
                                $"'{name}' can observe entry state in the first body statement/condition, but the generated wrapper executes statements before the dynamic batch.",
                                variable,
                                constructName: name);
                        }
                        else
                        {
                            AddWarning(
                                _diagnostics,
                                DynamicSqlDiagnosticCodes.PreservedScopeConstruct,
                                $"'{name}' is preserved for statement-adjacent use only under the whole-body invariant; entry and caller-boundary error/rowcount state can differ.",
                                variable,
                                constructName: name);
                        }
                        break;

                    case "@@IDENTITY":
                    case "@@TRANCOUNT":
                    case "@@FETCH_STATUS":
                    case "@@OPTIONS":
                    case "@@SPID":
                        AddWarning(
                            _diagnostics,
                            DynamicSqlDiagnosticCodes.PreservedScopeConstruct,
                            $"'{name}' is preserved only under the whole-body invariant.",
                            variable,
                            constructName: name);
                        break;

                    default:
                        AddGate(
                            _diagnostics,
                            DynamicSqlDiagnosticCodes.UnrecognizedConstruct,
                            $"Global variable '{name}' is not in the verified preservation inventory.",
                            variable,
                            constructName: name ?? "GlobalVariable",
                            kind: DynamicSqlDiagnosticKind.UnsupportedConstruct);
                        break;
                }
            }

            private void HandleFunctionCall(FunctionCall function)
            {
                var name = function.FunctionName?.Value;
                if (!string.IsNullOrWhiteSpace(name))
                {
                    if (ModuleIdentityFunctionNames.Contains(name))
                    {
                        AddGate(
                            _diagnostics,
                            DynamicSqlDiagnosticCodes.ModuleIdentity,
                            $"Function '{name}()' returns module-identity/line information that changes inside a sys.sp_executesql batch.",
                            function,
                            constructName: name);
                    }
                    else if (ScopeFunctionNames.Contains(name))
                    {
                        AddWarning(
                            _diagnostics,
                            DynamicSqlDiagnosticCodes.PreservedScopeConstruct,
                            $"Function '{name}()' is preserved only under the whole-body invariant and verified module/permission preconditions.",
                            function,
                            constructName: name);
                    }
                }

                if (function.CallTarget is MultiPartIdentifierCallTarget or
                    UserDefinedTypeCallTarget)
                {
                    MarkSchemaObjectReference();
                }
            }

            private void HandleParameterlessCall(ParameterlessCall call)
            {
                if (call.ParameterlessCallType is
                    ParameterlessCallType.SystemUser or
                    ParameterlessCallType.CurrentUser or
                    ParameterlessCallType.SessionUser or
                    ParameterlessCallType.User)
                {
                    AddWarning(
                        _diagnostics,
                        DynamicSqlDiagnosticCodes.PreservedScopeConstruct,
                        $"Context function '{call.ParameterlessCallType}' is preserved only under the whole-body invariant and verified permission preconditions.",
                        call,
                        constructName: call.ParameterlessCallType.ToString());
                }
            }

            private void HandleNamedTableReference(NamedTableReference reference)
            {
                var schemaObject = reference.SchemaObject;
                var baseName = schemaObject?.BaseIdentifier?.Value;

                if (DynamicSqlSourceCorrespondence.IsTemporaryObjectName(schemaObject))
                {
                    RegisterTemporaryTableReference(baseName!, reference, isCreated: false);
                    return;
                }

                MarkSchemaObjectReference();
            }

            private void RegisterTemporaryTableReference(
                string rawName,
                TSqlFragment fragment,
                bool isCreated)
            {
                var name = rawName;

                if (isCreated)
                    _createdTempTables.Add(name);

                _tempTableReferences.Add(name);

                if (!_tempTableNames.Add(name))
                    return;

                AddWarning(
                    _diagnostics,
                    DynamicSqlDiagnosticCodes.TempTablePreserved,
                    $"Temporary table '{name}' is used wholly inside the preserved body; temporary-object lifetime and visibility are preserved only under the whole-body invariant.",
                    fragment,
                    constructName: name,
                    parameterName: name);
            }

            private void MarkSchemaObjectReference()
            {
                _hasSchemaObjectReferences = true;
                _requiresPermissions = true;
            }

            private void HandleStatement(TSqlStatement statement)
            {
                switch (statement)
                {
                    case BeginEndAtomicBlockStatement:
                        AddGate(
                            _diagnostics,
                            DynamicSqlDiagnosticCodes.UnrecognizedConstruct,
                            "Atomic BEGIN...END block is not in the verified preservation inventory.",
                            statement,
                            constructName: "BEGIN...END ATOMIC",
                            kind: DynamicSqlDiagnosticKind.UnsupportedConstruct);
                        return;

                    case BeginEndBlockStatement:
                    case IfStatement:
                    case WhileStatement:
                    case BreakStatement:
                    case ContinueStatement:
                    case PrintStatement:
                    case WaitForStatement:
                        return;

                    case TryCatchStatement:
                        AddWarning(
                            _diagnostics,
                            DynamicSqlDiagnosticCodes.ErrorHandlingPreserved,
                            "TRY...CATCH is preserved only under the whole-body invariant; error identity operations are separately gated.",
                            statement,
                            constructName: "TRY...CATCH");
                        return;

                    case GoToStatement:
                    case LabelStatement:
                        AddWarning(
                            _diagnostics,
                            DynamicSqlDiagnosticCodes.GotoLabelPreserved,
                            "GOTO/label control flow is preserved only when both labels and jumps remain wholly inside the complete body.",
                            statement,
                            constructName: statement is GoToStatement ? "GOTO" : "LABEL");
                        return;

                    case ThrowStatement:
                        AddWarning(
                            _diagnostics,
                            DynamicSqlDiagnosticCodes.ErrorHandlingPreserved,
                            "THROW is preserved only under the whole-body invariant; escaping error context is a residual limitation.",
                            statement,
                            constructName: "THROW");
                        return;

                    case RaiseErrorStatement:
                    case RaiseErrorLegacyStatement:
                        AddWarning(
                            _diagnostics,
                            DynamicSqlDiagnosticCodes.ErrorHandlingPreserved,
                            "RAISERROR is preserved only under the whole-body invariant; escaping error context is a residual limitation.",
                            statement,
                            constructName: "RAISERROR");
                        return;

                    case BeginTransactionStatement:
                    case SaveTransactionStatement:
                    case CommitTransactionStatement:
                    case RollbackTransactionStatement:
                        AddWarning(
                            _diagnostics,
                            DynamicSqlDiagnosticCodes.TransactionPreserved,
                            "Transaction control is preserved only under the whole-body invariant; error/rollback boundary behavior remains a documented limitation.",
                            statement,
                            constructName: statement.GetType().Name);
                        return;

                    case UseStatement:
                        _requiresPermissions = true;
                        AddWarning(
                            _diagnostics,
                            DynamicSqlDiagnosticCodes.UseStatementPreserved,
                            "USE database context lasts to the end of the sys.sp_executesql statement, matching procedure exit for a whole-body wrapper; cross-database permissions remain subject to the caller-permission precondition.",
                            statement,
                            constructName: "USE");
                        return;

                    case ExecuteStatement execute:
                        MarkSchemaObjectReference();
                        AddWarning(
                            _diagnostics,
                            DynamicSqlDiagnosticCodes.NestedExecuteDynamicPreserved,
                            "Nested EXECUTE/dynamic SQL is preserved verbatim and opaque; its text is never analyzed or rewritten, nesting levels change, and caller permissions are required.",
                            statement,
                            constructName: execute.ExecuteSpecification?.ExecutableEntity is ExecutableStringList
                                ? "EXECUTE (dynamic SQL)"
                                : "EXECUTE");

                        if (execute.ExecuteSpecification?.ExecuteContext != null)
                        {
                            AddGate(
                                _diagnostics,
                                DynamicSqlDiagnosticCodes.ExecuteAsOrRevert,
                                "EXECUTE ... AS context switching inside the body is not supported because security-context scope/stack behavior changes across the dynamic-batch boundary.",
                                execute.ExecuteSpecification.ExecuteContext.Kind == ExecuteAsOption.Caller
                                    ? execute.ExecuteSpecification
                                    : execute.ExecuteSpecification,
                                constructName: "EXECUTE AS");
                        }
                        return;

                    case ExecuteAsStatement:
                    case RevertStatement:
                        AddGate(
                            _diagnostics,
                            DynamicSqlDiagnosticCodes.ExecuteAsOrRevert,
                            "EXECUTE AS/REVERT inside the procedure body is not supported because security-context stack and scope interact with the dynamic-batch boundary.",
                            statement,
                            constructName: statement is ExecuteAsStatement ? "EXECUTE AS" : "REVERT");
                        return;

                    case SetUserStatement:
                        AddGate(
                            _diagnostics,
                            DynamicSqlDiagnosticCodes.NonTemporaryDdlOrAdministrative,
                            "SETUSER impersonation is a security-context switch and is not in the verified preservation inventory.",
                            statement,
                            constructName: "SETUSER",
                            kind: DynamicSqlDiagnosticKind.UnsupportedConstruct);
                        return;

                    case ReturnStatement:
                        AddGate(
                            _diagnostics,
                            DynamicSqlDiagnosticCodes.ReturnStatement,
                            "RETURN is not supported in initial preservation-only Mode A: bare RETURN exits only the dynamic batch and RETURN <value> is not allowed in dynamic SQL.",
                            statement,
                            constructName: "RETURN");
                        return;

                    case DeclareVariableStatement:
                        return;

                    case DeclareTableVariableStatement tableVariable:
                        HandleTableVariableDeclaration(tableVariable);
                        return;

                    case DeclareCursorStatement declareCursor:
                        HandleCursorDefinition(declareCursor.CursorDefinition);
                        AddWarning(
                            _diagnostics,
                            DynamicSqlDiagnosticCodes.LocalCursorPreserved,
                            "A named cursor is kept wholly inside the dynamic batch; cursor visibility is preserved only under the whole-body invariant.",
                            declareCursor,
                            constructName: "CURSOR");
                        return;

                    case OpenCursorStatement openCursor:
                        HandleCursorOperation(openCursor, openCursor.Cursor);
                        return;

                    case FetchCursorStatement fetchCursor:
                        HandleCursorOperation(fetchCursor, fetchCursor.Cursor);
                        return;

                    case CloseCursorStatement closeCursor:
                        HandleCursorOperation(closeCursor, closeCursor.Cursor);
                        return;

                    case DeallocateCursorStatement deallocateCursor:
                        HandleCursorOperation(deallocateCursor, deallocateCursor.Cursor);
                        return;

                    case SetVariableStatement setVariable:
                        if (setVariable.CursorDefinition != null)
                        {
                            HandleCursorDefinition(setVariable.CursorDefinition);
                            AddWarning(
                                _diagnostics,
                                DynamicSqlDiagnosticCodes.LocalCursorPreserved,
                                "A cursor variable is assigned wholly inside the dynamic batch; cursor visibility is preserved only under the whole-body invariant.",
                                setVariable,
                                constructName: "CURSOR");
                        }
                        return;

                    case SelectStatement select:
                        if (select.Into != null)
                        {
                            var intoName = select.Into.BaseIdentifier?.Value ?? string.Empty;
                            if (DynamicSqlSourceCorrespondence.IsTemporaryIdentifier(intoName))
                            {
                                RegisterTemporaryTableReference(
                                    intoName,
                                    select,
                                    isCreated: true);
                            }
                            else
                            {
                                AddGate(
                                    _diagnostics,
                                    DynamicSqlDiagnosticCodes.NonTemporaryDdlOrAdministrative,
                                    "SELECT ... INTO a non-temporary table is DDL and is not supported in preservation-only Mode A.",
                                    select.Into,
                                    constructName: "SELECT INTO",
                                    kind: DynamicSqlDiagnosticKind.UnsupportedConstruct);
                            }
                        }
                        return;

                    case InsertStatement insert:
                        AddWarning(
                            _diagnostics,
                            DynamicSqlDiagnosticCodes.InsertTargetNotModeled,
                            "INSERT target/columns are not modeled; the statement is preserved verbatim with closure validation only.",
                            insert,
                            constructName: "INSERT");
                        return;

                    case UpdateStatement update:
                        return;

                    case DeleteStatement delete:
                        return;

                    case MergeStatement merge:
                        AddGate(
                            _diagnostics,
                            DynamicSqlDiagnosticCodes.MergeStatement,
                            "MERGE is not modeled and is not eligible for preservation-only generation because target/actions cannot be verified.",
                            merge,
                            constructName: "MERGE",
                            kind: DynamicSqlDiagnosticKind.UnsupportedConstruct);
                        return;

                    case CreateTableStatement createTable:
                        var createName = createTable.SchemaObjectName?.BaseIdentifier?.Value
                            ?? string.Empty;
                        if (DynamicSqlSourceCorrespondence.IsTemporaryIdentifier(createName))
                        {
                            RegisterTemporaryTableReference(
                                createName,
                                createTable,
                                isCreated: true);
                        }
                        else
                        {
                            AddGate(
                                _diagnostics,
                                DynamicSqlDiagnosticCodes.NonTemporaryDdlOrAdministrative,
                                "Non-temporary CREATE TABLE is DDL and is not supported in preservation-only Mode A.",
                                createTable,
                                constructName: "CREATE TABLE",
                                kind: DynamicSqlDiagnosticKind.UnsupportedConstruct);
                        }
                        return;

                    case TruncateTableStatement truncate:
                        var truncateName = truncate.TableName?.BaseIdentifier?.Value
                            ?? string.Empty;
                        if (DynamicSqlSourceCorrespondence.IsTemporaryIdentifier(truncateName))
                        {
                            RegisterTemporaryTableReference(
                                truncateName,
                                truncate,
                                isCreated: false);
                        }
                        else
                        {
                            AddGate(
                                _diagnostics,
                                DynamicSqlDiagnosticCodes.NonTemporaryDdlOrAdministrative,
                                "TRUNCATE TABLE on a non-temporary table is DDL and is not supported in preservation-only Mode A.",
                                truncate,
                                constructName: "TRUNCATE TABLE",
                                kind: DynamicSqlDiagnosticKind.UnsupportedConstruct);
                        }
                        return;

                    case DropTableStatement dropTable:
                        var dropObjects = dropTable.Objects?.ToList()
                            ?? new List<SchemaObjectName>();
                        var hasNonTemporary = dropObjects.Any(o =>
                            !DynamicSqlSourceCorrespondence.IsTemporaryObjectName(o));

                        if (dropObjects.Count == 0 || hasNonTemporary)
                        {
                            AddGate(
                                _diagnostics,
                                DynamicSqlDiagnosticCodes.NonTemporaryDdlOrAdministrative,
                                "DROP TABLE on a non-temporary table is DDL and is not supported in preservation-only Mode A.",
                                dropTable,
                                constructName: "DROP TABLE",
                                kind: DynamicSqlDiagnosticKind.UnsupportedConstruct);
                        }
                        else
                        {
                            foreach (var dropped in dropObjects)
                            {
                                RegisterTemporaryTableReference(
                                    dropped.BaseIdentifier?.Value ?? string.Empty,
                                    dropTable,
                                    isCreated: false);
                            }
                        }
                        return;

                    case PredicateSetStatement predicateSet:
                        HandlePredicateSetStatement(predicateSet);
                        return;

                    case SetCommandStatement:
                    case SetRowCountStatement:
                    case SetTransactionIsolationLevelStatement:
                    case SetIdentityInsertStatement:
                    case SetStatisticsStatement:
                    case SetTextSizeStatement:
                    case SetOffsetsStatement:
                        AddWarning(
                            _diagnostics,
                            DynamicSqlDiagnosticCodes.RuntimeSetOptionPreserved,
                            "A runtime SET option is preserved only under the whole-body invariant and is restored at dynamic-batch exit like a procedure exit.",
                            statement,
                            constructName: statement.GetType().Name);
                        return;

                    default:
                        HandleUnclassifiedStatement(statement);
                        return;
                }
            }

            private void HandleUnclassifiedStatement(TSqlStatement statement)
            {
                if (IsKnownDdlOrAdministrative(statement, out var constructName))
                {
                    AddGate(
                        _diagnostics,
                        DynamicSqlDiagnosticCodes.NonTemporaryDdlOrAdministrative,
                        $"Statement '{constructName}' is DDL/administrative and is not supported in preservation-only Mode A.",
                        statement,
                        constructName: constructName,
                        kind: DynamicSqlDiagnosticKind.UnsupportedConstruct);
                }
                else
                {
                    AddGate(
                        _diagnostics,
                        DynamicSqlDiagnosticCodes.UnrecognizedConstruct,
                        $"Statement '{constructName}' is not in the verified preservation inventory.",
                        statement,
                        constructName: constructName,
                        kind: DynamicSqlDiagnosticKind.UnsupportedConstruct);
                }
            }

            private static bool IsKnownDdlOrAdministrative(
                TSqlStatement statement,
                out string constructName)
            {
                constructName = statement.GetType().Name;

                var typeName = statement.GetType().Name;
                var isDdlByName =
                    typeName.StartsWith("Create", StringComparison.Ordinal) ||
                    typeName.StartsWith("Alter", StringComparison.Ordinal) ||
                    typeName.StartsWith("Drop", StringComparison.Ordinal) ||
                    typeName.StartsWith("Backup", StringComparison.Ordinal) ||
                    typeName.StartsWith("Restore", StringComparison.Ordinal) ||
                    typeName.StartsWith("Rename", StringComparison.Ordinal) ||
                    typeName.StartsWith("SetError", StringComparison.Ordinal) ||
                    typeName is "EnableDisableTriggerStatement" or
                        "AddSensitivityClassificationStatement" or
                        "AddSignatureStatement" or
                        "DropSensitivityClassificationStatement" or
                        "LineNoStatement" or
                        "SetOffsetsStatement" or
                        "ExternalResourcePoolStatement" or
                        "ResourcePoolStatement" or
                        "EventSessionStatement" or
                        "IndexDefinition";

                if (isDdlByName ||
                    statement is BulkInsertStatement ||
                    statement is InsertBulkStatement ||
                    statement is DbccStatement ||
                    statement is BackupDatabaseStatement ||
                    statement is BackupTransactionLogStatement ||
                    statement is BackupCertificateStatement ||
                    statement is BackupMasterKeyStatement ||
                    statement is BackupServiceMasterKeyStatement ||
                    statement is RestoreStatement ||
                    statement is RestoreMasterKeyStatement ||
                    statement is RestoreServiceMasterKeyStatement ||
                    statement is CheckpointStatement ||
                    statement is ReconfigureStatement ||
                    statement is KillStatement ||
                    statement is KillQueryNotificationSubscriptionStatement ||
                    statement is KillStatsJobStatement ||
                    statement is ShutdownStatement ||
                    statement is GrantStatement ||
                    statement is DenyStatement ||
                    statement is RevokeStatement ||
                    statement is GrantStatement80 ||
                    statement is DenyStatement80 ||
                    statement is RevokeStatement80 ||
                    statement is SetErrorLevelStatement ||
                    statement is UpdateStatisticsStatement ||
                    statement is UpdateTextStatement ||
                    statement is WriteTextStatement ||
                    statement is ReadTextStatement ||
                    statement is DiskStatement ||
                    statement is CopyStatement ||
                    statement is BeginDialogStatement ||
                    statement is BeginConversationTimerStatement ||
                    statement is ReceiveStatement ||
                    statement is SendStatement ||
                    statement is EndConversationStatement ||
                    statement is MoveConversationStatement ||
                    statement is GetConversationGroupStatement)
                {
                    return true;
                }

                return false;
            }

            private void HandleCursorDefinition(CursorDefinition? definition)
            {
                if (definition?.Options == null)
                    return;

                foreach (var option in definition.Options)
                {
                    if (string.Equals(
                            option.OptionKind.ToString(),
                            "Global",
                            StringComparison.OrdinalIgnoreCase))
                    {
                        AddGate(
                            _diagnostics,
                            DynamicSqlDiagnosticCodes.UnrecognizedConstruct,
                            "GLOBAL cursors are not in the verified local-cursor preservation inventory.",
                            option,
                            constructName: "GLOBAL CURSOR",
                            kind: DynamicSqlDiagnosticKind.UnsupportedConstruct);
                    }
                }
            }

            private void HandleCursorOperation(
                TSqlStatement statement,
                CursorId? cursor)
            {
                if (cursor == null)
                    return;

                if (cursor.IsGlobal)
                {
                    AddGate(
                        _diagnostics,
                        DynamicSqlDiagnosticCodes.UnrecognizedConstruct,
                        "Operations on GLOBAL cursors are not in the verified local-cursor preservation inventory.",
                        statement,
                        constructName: "GLOBAL CURSOR",
                        kind: DynamicSqlDiagnosticKind.UnsupportedConstruct);
                    return;
                }

                AddWarning(
                    _diagnostics,
                    DynamicSqlDiagnosticCodes.LocalCursorPreserved,
                    "A local cursor operation is preserved only when the cursor is created and used wholly inside the complete body.",
                    statement,
                    constructName: "CURSOR",
                    parameterName: cursor.Name?.Value);
            }

            private void HandlePredicateSetStatement(PredicateSetStatement statement)
            {
                var options = statement.Options;

                var ansiOrQuoted =
                    options.HasFlag(SetOptions.AnsiNulls) ||
                    options.HasFlag(SetOptions.QuotedIdentifier) ||
                    options.HasFlag(SetOptions.AnsiDefaults) ||
                    options.HasFlag(SetOptions.AnsiNullDfltOn) ||
                    options.HasFlag(SetOptions.AnsiNullDfltOff);

                if (ansiOrQuoted)
                {
                    AddGate(
                        _diagnostics,
                        DynamicSqlDiagnosticCodes.InBodyAnsiOrQuotedIdentifierSet,
                        $"SET ANSI_NULLS/QUOTED_IDENTIFIER behavior ({statement.Options} {(statement.IsOn ? "ON" : "OFF")}) differs inside a nested dynamic batch and is not supported in initial Mode A.",
                        statement,
                        constructName: "SET " + statement.Options);
                    return;
                }

                var batchControl =
                    options.HasFlag(SetOptions.ParseOnly) ||
                    options.HasFlag(SetOptions.NoExec) ||
                    options.HasFlag(SetOptions.FmtOnly) ||
                    options.HasFlag(SetOptions.ShowPlanXml) ||
                    options.HasFlag(SetOptions.ShowPlanAll) ||
                    options.HasFlag(SetOptions.ShowPlanText);

                if (batchControl)
                {
                    AddGate(
                        _diagnostics,
                        DynamicSqlDiagnosticCodes.BatchControlSetOption,
                        $"Batch/parse-control SET option ({statement.Options}) is not supported inside a dynamic-SQL procedure body.",
                        statement,
                        constructName: "SET " + statement.Options);
                    return;
                }

                AddWarning(
                    _diagnostics,
                    DynamicSqlDiagnosticCodes.RuntimeSetOptionPreserved,
                    $"Runtime SET option ({statement.Options} {(statement.IsOn ? "ON" : "OFF")}) is preserved only under the whole-body invariant and is restored at dynamic-batch exit like a procedure exit.",
                    statement,
                    constructName: "SET " + statement.Options);
            }

            private void CheckOutputClause(DataModificationSpecification? specification)
            {
                if (specification == null)
                    return;

                if (specification.OutputClause != null ||
                    specification.OutputIntoClause != null)
                {
                    AddWarning(
                        _diagnostics,
                        DynamicSqlDiagnosticCodes.OutputClausePreserved,
                        "An OUTPUT clause is not modeled and is preserved verbatim with closure validation only.",
                        (TSqlFragment?)specification.OutputIntoClause ??
                        specification.OutputClause,
                        constructName: "OUTPUT");
                }
            }

            private static bool IsCursorDataType(DataTypeReference? dataType)
            {
                return dataType is SqlDataTypeReference sqlType &&
                       sqlType.SqlDataTypeOption == SqlDataTypeOption.Cursor;
            }

            private bool IsEntryReaching(int offset)
            {
                foreach (var span in _entrySpans)
                {
                    if (offset >= span.Start && offset < span.End)
                        return true;
                }

                return false;
            }

            private static void BuildEntrySpans(
                IEnumerable<TSqlStatement> statements,
                List<Span> spans)
            {
                CollectEntryFromList(statements, spans);
            }

            private static void CollectEntryFromList(
                IEnumerable<TSqlStatement> statements,
                List<Span> spans)
            {
                foreach (var statement in statements)
                {
                    if (statement is LabelStatement ||
                        statement is DeclareVariableStatement ||
                        statement is DeclareTableVariableStatement)
                    {
                        spans.Add(new Span(
                            statement.StartOffset,
                            statement.StartOffset + statement.FragmentLength));
                        continue;
                    }

                    switch (statement)
                    {
                        case BeginEndBlockStatement block:
                            if (block.StatementList?.Statements.Count > 0)
                            {
                                CollectEntryFromList(
                                    block.StatementList.Statements,
                                    spans);
                            }
                            else
                            {
                                spans.Add(new Span(
                                    block.StartOffset,
                                    block.StartOffset + block.FragmentLength));
                            }
                            return;

                        case TryCatchStatement tryCatch:
                            if (tryCatch.TryStatements?.Statements.Count > 0)
                            {
                                CollectEntryFromList(
                                    tryCatch.TryStatements.Statements,
                                    spans);
                            }
                            else
                            {
                                spans.Add(new Span(
                                    tryCatch.StartOffset,
                                    tryCatch.StartOffset + tryCatch.FragmentLength));
                            }
                            return;

                        default:
                            spans.Add(new Span(
                                statement.StartOffset,
                                statement.StartOffset + statement.FragmentLength));
                            return;
                    }
                }
            }

            private sealed class Visitor : TSqlFragmentVisitor
            {
                private readonly BodyScanContext _context;

                public Visitor(BodyScanContext context)
                {
                    _context = context;
                }

                public override void Visit(TSqlFragment node)
                {
                    switch (node)
                    {
                        case Identifier identifier:
                            if (!string.IsNullOrWhiteSpace(identifier.Value))
                                _context._allNames.Add(identifier.Value);
                            break;

                        case VariableReference variableReference:
                            _context.HandleVariableReference(variableReference);
                            break;

                        case DeclareVariableElement declaration:
                            _context.HandleDeclaration(declaration);
                            break;

                        case GlobalVariableExpression globalVariable:
                            _context.HandleGlobalVariable(globalVariable);
                            break;

                        case FunctionCall functionCall:
                            _context.HandleFunctionCall(functionCall);
                            break;

                        case ParameterlessCall parameterlessCall:
                            _context.HandleParameterlessCall(parameterlessCall);
                            break;

                        case NamedTableReference namedTableReference:
                            _context.HandleNamedTableReference(namedTableReference);
                            break;

                        case SchemaObjectFunctionTableReference schemaFunction:
                            _context.MarkSchemaObjectReference();
                            break;

                        case OpenRowsetTableReference:
                        case OpenQueryTableReference:
                        case OpenXmlTableReference:
                        case FullTextTableReference:
                        case BulkOpenRowset:
                        case InternalOpenRowset:
                        case OpenRowsetCosmos:
                        case AdHocTableReference:
                        case ChangeTableChangesTableReference:
                        case ChangeTableVersionTableReference:
                            _context.MarkSchemaObjectReference();
                            break;

                        case DataModificationSpecification dataModification:
                            _context.CheckOutputClause(dataModification);
                            break;

                        case TSqlStatement statement:
                            _context.HandleStatement(statement);
                            break;
                    }

                    base.Visit(node);
                }
            }
        }
    }
}
