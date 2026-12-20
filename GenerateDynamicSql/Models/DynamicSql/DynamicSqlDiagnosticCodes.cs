namespace GenerateDynamicSql.Models.DynamicSql
{
    /// <summary>
    /// Stable diagnostic codes emitted by the Dynamic SQL Generator.
    /// </summary>
    public static class DynamicSqlDiagnosticCodes
    {
        /// <summary>Input or required metadata is missing or invalid.</summary>
        public const string InputInvalid = "DSG-INPUT-001";
        /// <summary>Procedure metadata (name, schema, or span) is invalid.</summary>
        public const string ProcedureMetadataInvalid = "DSG-INPUT-002";
        /// <summary>Expected source hash does not match the original script.</summary>
        public const string SourceHashMismatch = "DSG-INPUT-003";
        /// <summary>The Analysis Model snapshot is invalid or missing required data.</summary>
        public const string AnalysisModelInvalid = "DSG-MODEL-001";
        /// <summary>Analysis Model referential integrity failed.</summary>
        public const string ModelReferentialIntegrity = "DSG-MODEL-002";
        /// <summary>Analysis Model offsets are outside the original script.</summary>
        public const string ModelOffsetOutOfBounds = "DSG-MODEL-003";
        /// <summary>The original SQL script could not be parsed.</summary>
        public const string SourceParseFailure = "DSG-MODEL-004";
        /// <summary>The source script does not correspond to the procedure metadata/model.</summary>
        public const string SourceCorrespondenceFailure = "DSG-MODEL-005";
        /// <summary>A scope could not be anchored to a matching parsed AST node.</summary>
        public const string ScopeAnchorMismatch = "DSG-MODEL-006";
        /// <summary>A predicate or fragment could not be anchored to a parsed AST node.</summary>
        public const string PredicateAnchorMismatch = "DSG-MODEL-007";
        /// <summary>A parameter usage could not be anchored to a variable reference.</summary>
        public const string ParameterUsageAnchorMismatch = "DSG-MODEL-008";
        /// <summary>Procedure parameter metadata disagrees between AST and Analysis Model.</summary>
        public const string ParameterMetadataMismatch = "DSG-MODEL-009";
        /// <summary>Unsupported mode, option, or selection was requested.</summary>
        public const string UnsupportedOption = "DSG-OPTION-001";
        /// <summary>RETURN statement is present in the procedure body.</summary>
        public const string ReturnStatement = "DSG-GATE-001";
        /// <summary>Module identity function or variable is present in the body.</summary>
        public const string ModuleIdentity = "DSG-GATE-002";
        /// <summary>Entry-reaching @@ROWCOUNT or @@ERROR is present in the body.</summary>
        public const string EntryReachingRowCountOrError = "DSG-GATE-003";
        /// <summary>In-body SET ANSI_NULLS or SET QUOTED_IDENTIFIER is present.</summary>
        public const string InBodyAnsiOrQuotedIdentifierSet = "DSG-GATE-004";
        /// <summary>Batch/parse-control SET option is present in the body.</summary>
        public const string BatchControlSetOption = "DSG-GATE-005";
        /// <summary>In-body EXECUTE AS or REVERT is present.</summary>
        public const string ExecuteAsOrRevert = "DSG-GATE-006";
        /// <summary>Procedure parameter type is table-valued, cursor, or unsupported user-defined type.</summary>
        public const string UnsupportedParameterType = "DSG-GATE-007";
        /// <summary>A referenced variable is neither a procedure parameter nor declared in the body.</summary>
        public const string UnresolvedVariable = "DSG-GATE-008";
        /// <summary>Duplicate or conflicting parameter/variable declarations were found.</summary>
        public const string DuplicateDeclaration = "DSG-GATE-009";
        /// <summary>Non-temporary DDL, administrative, or security statement is present.</summary>
        public const string NonTemporaryDdlOrAdministrative = "DSG-GATE-010";
        /// <summary>MERGE statement is present in the source.</summary>
        public const string MergeStatement = "DSG-GATE-011";
        /// <summary>Unresolved SET clause columns or DML target metadata were reported by the model.</summary>
        public const string UnresolvedDmlMetadata = "DSG-GATE-012";
        /// <summary>An Unsupported or Unknown analysis element was found.</summary>
        public const string UnsupportedOrUnknownAnalysis = "DSG-GATE-013";
        /// <summary>An unclassified or unrecognized SQL statement/construct was found.</summary>
        public const string UnrecognizedConstruct = "DSG-GATE-014";
        /// <summary>Creation-time ANSI_NULLS/QUOTED_IDENTIFIER metadata is missing, off, or invalid.</summary>
        public const string ModuleSetOptionMetadata = "DSG-GATE-015";
        /// <summary>Caller permissions for dynamic SQL were not acknowledged.</summary>
        public const string CallerPermissionsUnverified = "DSG-GATE-016";
        /// <summary>Generated variable naming could not be made collision-free.</summary>
        public const string GeneratedNameCollision = "DSG-GATE-017";
        /// <summary>Parameter closure or declaration/binding consistency failed.</summary>
        public const string ParameterClosure = "DSG-GATE-018";
        /// <summary>A statement exists outside the single procedure body.</summary>
        public const string StatementOutsideBody = "DSG-GATE-019";
        /// <summary>A model declaration does not correspond to source declarations.</summary>
        public const string DeclarationCorrespondence = "DSG-MODEL-010";
        /// <summary>Preserved scope-sensitive construct warning.</summary>
        public const string PreservedScopeConstruct = "DSG-WARN-001";
        /// <summary>Preserved partial-analysis warning.</summary>
        public const string PartialAnalysisPreserved = "DSG-WARN-002";
        /// <summary>Preserved ambiguous-analysis warning.</summary>
        public const string AmbiguousAnalysisPreserved = "DSG-WARN-003";
        /// <summary>Preserved Other predicate leaf warning.</summary>
        public const string OtherPredicatePreserved = "DSG-WARN-004";
        /// <summary>Preserved temporary table construct warning.</summary>
        public const string TempTablePreserved = "DSG-WARN-005";
        /// <summary>Preserved table variable warning.</summary>
        public const string TableVariablePreserved = "DSG-WARN-006";
        /// <summary>Preserved local cursor warning.</summary>
        public const string LocalCursorPreserved = "DSG-WARN-007";
        /// <summary>Preserved transaction statement warning.</summary>
        public const string TransactionPreserved = "DSG-WARN-008";
        /// <summary>Preserved TRY/CATCH/THROW/RAISERROR warning.</summary>
        public const string ErrorHandlingPreserved = "DSG-WARN-009";
        /// <summary>Preserved GOTO or label warning.</summary>
        public const string GotoLabelPreserved = "DSG-WARN-010";
        /// <summary>Preserved opaque nested EXEC or dynamic SQL warning.</summary>
        public const string NestedExecuteDynamicPreserved = "DSG-WARN-011";
        /// <summary>Preserved USE statement warning.</summary>
        public const string UseStatementPreserved = "DSG-WARN-012";
        /// <summary>Preserved runtime SET option warning.</summary>
        public const string RuntimeSetOptionPreserved = "DSG-WARN-013";
        /// <summary>Preserved OUTPUT clause warning.</summary>
        public const string OutputClausePreserved = "DSG-WARN-014";
        /// <summary>Preserved INSERT whose target/columns are not modeled warning.</summary>
        public const string InsertTargetNotModeled = "DSG-WARN-015";
        /// <summary>Preserved procedure-header EXECUTE AS warning.</summary>
        public const string HeaderExecuteAsPreserved = "DSG-WARN-016";
        /// <summary>Preserved function-call SET clause warning.</summary>
        public const string FunctionCallSetPreserved = "DSG-WARN-017";
        /// <summary>Informational acknowledgement of caller permission precondition.</summary>
        public const string CallerPermissionsAcknowledged = "DSG-INFO-001";
        /// <summary>Generated script failed parser validation.</summary>
        public const string OutputParseFailure = "DSG-FAIL-001";
        /// <summary>Generated script failed structural validation.</summary>
        public const string OutputStructuralFailure = "DSG-FAIL-002";
        /// <summary>Embedded dynamic SQL failed inner validation.</summary>
        public const string InnerSqlValidationFailure = "DSG-FAIL-003";
        /// <summary>Unexpected internal generation error.</summary>
        public const string InternalFailure = "DSG-FAIL-004";
    }
}
