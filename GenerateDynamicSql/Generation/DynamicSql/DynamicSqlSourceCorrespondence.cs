using System.Security.Cryptography;
using System.Text;
using GenerateDynamicSql.Models.DynamicSql;
using GenerateDynamicSql.Models.Join;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace GenerateDynamicSql.Generation.DynamicSql
{
    /// <summary>
    /// Centralizes the fixed ScriptDom parser configuration and source
    /// correspondence checks shared by the generation stages.
    /// </summary>
    internal static class DynamicSqlSourceCorrespondence
    {
        public static TSql160Parser CreateParser()
            => new TSql160Parser(initialQuotedIdentifiers: true);

        public static TSqlFragment ParseSql(string sql, out IList<ParseError> errors)
        {
            using var reader = new StringReader(sql);
            return CreateParser().Parse(reader, out errors);
        }

        public static string ComputeSha256Hex(string value)
        {
            var bytes = Encoding.UTF8.GetBytes(value);
            var hash = SHA256.HashData(bytes);
            return Convert.ToHexString(hash);
        }

        public static bool IsValidSqlVariableName(string? name)
        {
            if (string.IsNullOrEmpty(name) || name.Length < 2 || name[0] != '@')
                return false;

            if (name[1] == '@')
                return false;

            for (var i = 1; i < name.Length; i++)
            {
                var c = name[i];
                if (!(char.IsLetterOrDigit(c) || c == '_' || c == '@' || c == '#' || c == '$'))
                    return false;
            }

            return true;
        }

        public static bool IsValidVariablePrefix(string? prefix)
        {
            if (string.IsNullOrEmpty(prefix) || prefix.Length < 2 || prefix[0] != '@' || prefix[1] == '@')
                return false;

            for (var i = 1; i < prefix.Length; i++)
            {
                var c = prefix[i];
                if (!(char.IsLetterOrDigit(c) || c == '_'))
                    return false;
            }

            return true;
        }

        public static string GenerateFragmentText(TSqlFragment fragment)
        {
            var generator = new Sql160ScriptGenerator();
            generator.GenerateScript(fragment, out var text);
            return text.Trim();
        }

        public static bool IsTemporaryObjectName(SchemaObjectName? name)
        {
            var baseName = name?.BaseIdentifier?.Value;
            return !string.IsNullOrEmpty(baseName) &&
                   baseName.StartsWith("#", StringComparison.Ordinal);
        }

        public static bool IsTemporaryIdentifier(string? identifier)
            => !string.IsNullOrEmpty(identifier) &&
               identifier.StartsWith("#", StringComparison.Ordinal);

        public static string FormatParseErrors(IList<ParseError> errors)
        {
            if (errors.Count == 0)
                return string.Empty;

            const int maxReported = 5;
            var messages = errors
                .Take(maxReported)
                .Select(e =>
                    $"line {e.Line}, column {e.Column}: {e.Message}")
                .ToList();

            if (errors.Count > maxReported)
                messages.Add($"({errors.Count - maxReported} more error(s) omitted)");

            return string.Join("; ", messages);
        }

        public static bool TryParseProcedureSnippet(
            string definitions,
            out ProcedureStatementBody? procedure,
            out IList<ParseError> errors)
        {
            var sql =
                "CREATE PROCEDURE dbo.__DSG_Snippet_Validation " +
                definitions +
                " AS BEGIN RETURN; END";

            var fragment = ParseSql(sql, out errors);
            procedure = null;

            if (errors.Count != 0)
                return false;

            if (fragment is not TSqlScript script ||
                script.Batches.Count != 1 ||
                script.Batches[0].Statements.Count != 1 ||
                script.Batches[0].Statements[0] is not ProcedureStatementBody body)
            {
                return false;
            }

            procedure = body;
            return true;
        }

        public static bool TryParseProcedureTypeSnippet(
            string typeText,
            out DataTypeReference? dataType,
            out IList<ParseError> errors)
        {
            dataType = null;

            var sql =
                "CREATE PROCEDURE dbo.__DSG_Type_Validation @__p " +
                typeText +
                " AS BEGIN RETURN; END";

            var fragment = ParseSql(sql, out errors);

            if (errors.Count != 0)
                return false;

            if (fragment is not TSqlScript script ||
                script.Batches.Count != 1 ||
                script.Batches[0].Statements.Count != 1 ||
                script.Batches[0].Statements[0] is not CreateProcedureStatement procedure ||
                procedure.Parameters.Count != 1)
            {
                return false;
            }

            var parameter = procedure.Parameters[0];

            if (!string.Equals(
                    parameter.VariableName?.Value,
                    "@__p",
                    StringComparison.OrdinalIgnoreCase) ||
                parameter.Modifier != ParameterModifier.None ||
                parameter.IsVarying ||
                parameter.Nullable != null ||
                parameter.Value != null)
            {
                return false;
            }

            if (procedure.StatementList?.Statements.Count != 1 ||
                procedure.StatementList.Statements[0] is not BeginEndBlockStatement block ||
                block.StatementList?.Statements.Count != 1 ||
                block.StatementList.Statements[0] is not ReturnStatement)
            {
                return false;
            }

            dataType = parameter.DataType;
            return dataType != null;
        }
    }

    internal sealed class DynamicSqlSourceInfo
    {
        public required string OriginalScript { get; init; }

        public required TSqlScript Script { get; init; }

        public required ProcedureStatementBody Procedure { get; init; }

        public required StatementList BodyStatementList { get; init; }

        public required IReadOnlyList<TSqlStatement> BodyStatements { get; init; }

        public required IReadOnlyList<TSqlStatement> StatementsOutsideBody { get; init; }

        public required IReadOnlyList<ProcedureParameter> ProcedureParameters { get; init; }

        public required string Header { get; init; }

        public required string Body { get; init; }

        public required string Suffix { get; init; }

        public required int FullBodyStartOffset { get; init; }

        public required int FullBodyLength { get; init; }

        public required bool BodySpanMatchesCompleteBody { get; init; }

        public required DynamicSqlAstIndex AstIndex { get; init; }
    }

    internal sealed class DynamicSqlAstIndex
    {
        public List<VariableReferenceSpan> VariableReferences { get; } = new();

        public List<ExpressionSpan> BooleanExpressions { get; } = new();

        public List<QueryRootSpan> QueryRoots { get; } = new();

        public List<BodyDeclarationSpan> BodyDeclarations { get; } = new();
    }

    internal sealed record VariableReferenceSpan(
        string Name,
        int StartOffset,
        int Length);

    internal sealed record ExpressionSpan(
        int StartOffset,
        int Length,
        string NodeType);

    internal sealed record QueryRootSpan(
        int StartOffset,
        int Length,
        SqlQueryScopeKind QueryKind);

    internal sealed record BodyDeclarationSpan(
        string Name,
        SqlParameterKind Kind,
        string? DataTypeText,
        int StartOffset,
        int Length,
        bool IsOutput);

    internal static class DynamicSqlSourceAnalyzer
    {
        public static DynamicSqlSourceInfo? Analyze(
            DynamicSqlGenerationRequest request,
            ICollection<DynamicSqlGenerationDiagnostic> diagnostics)
        {
            var scriptText = request.OriginalScript;
            var procedureInfo = request.Procedure;

            if (string.IsNullOrWhiteSpace(scriptText))
            {
                AddRejected(
                    diagnostics,
                    DynamicSqlDiagnosticCodes.InputInvalid,
                    "OriginalScript must contain a SQL stored procedure script.");
                return null;
            }

            var fragment = DynamicSqlSourceCorrespondence.ParseSql(
                scriptText,
                out var parseErrors);

            if (parseErrors.Count != 0)
            {
                AddRejected(
                    diagnostics,
                    DynamicSqlDiagnosticCodes.SourceParseFailure,
                    "OriginalScript could not be parsed: " +
                    DynamicSqlSourceCorrespondence.FormatParseErrors(parseErrors),
                    sourceOffset: parseErrors[0].Offset);
                return null;
            }

            if (fragment is not TSqlScript script)
            {
                AddRejected(
                    diagnostics,
                    DynamicSqlDiagnosticCodes.SourceCorrespondenceFailure,
                    "OriginalScript did not parse as a T-SQL script.");
                return null;
            }

            var allTopLevelStatements = script.Batches
                .SelectMany(batch => batch.Statements)
                .ToList();

            var procedures = allTopLevelStatements
                .OfType<ProcedureStatementBody>()
                .Where(IsAcceptedProcedureType)
                .ToList();

            if (procedures.Count == 0)
            {
                AddRejected(
                    diagnostics,
                    DynamicSqlDiagnosticCodes.SourceCorrespondenceFailure,
                    "OriginalScript must contain one CREATE, CREATE OR ALTER, or ALTER stored procedure wrapper.");
                return null;
            }

            if (procedures.Count > 1)
            {
                AddRejected(
                    diagnostics,
                    DynamicSqlDiagnosticCodes.SourceCorrespondenceFailure,
                    "OriginalScript must contain exactly one stored procedure wrapper.");
                return null;
            }

            var procedure = procedures[0];

            if (procedure.ProcedureReference?.Name == null)
            {
                AddRejected(
                    diagnostics,
                    DynamicSqlDiagnosticCodes.ProcedureMetadataInvalid,
                    "The parsed stored procedure wrapper has no procedure name.");
                return null;
            }

            var parsedName = procedure.ProcedureReference.Name.BaseIdentifier?.Value;
            var parsedSchema = procedure.ProcedureReference.Name.SchemaIdentifier?.Value;

            if (!string.Equals(
                    parsedName,
                    procedureInfo.ProcedureName,
                    StringComparison.OrdinalIgnoreCase))
            {
                AddRejected(
                    diagnostics,
                    DynamicSqlDiagnosticCodes.ProcedureMetadataInvalid,
                    $"Procedure name mismatch: request '{procedureInfo.ProcedureName}', parsed '{parsedName ?? "<none>"}'.");
                return null;
            }

            if (procedureInfo.SchemaName != null &&
                !string.Equals(
                    procedureInfo.SchemaName,
                    parsedSchema,
                    StringComparison.OrdinalIgnoreCase))
            {
                AddRejected(
                    diagnostics,
                    DynamicSqlDiagnosticCodes.ProcedureMetadataInvalid,
                    $"Procedure schema mismatch: request '{procedureInfo.SchemaName}', parsed '{parsedSchema ?? "<none>"}'.");
                return null;
            }

            var statementList = procedure.StatementList;

            if (statementList == null || statementList.Statements.Count == 0)
            {
                AddRejected(
                    diagnostics,
                    DynamicSqlDiagnosticCodes.SourceCorrespondenceFailure,
                    "The stored procedure body statement list is missing or empty.");
                return null;
            }

            var bodyStatements = statementList.Statements.ToList();
            var first = bodyStatements[0];
            var last = bodyStatements[^1];
            var fullStart = first.StartOffset;
            var fullEnd = last.StartOffset + last.FragmentLength;
            var fullLength = fullEnd - fullStart;

            if (fullStart < 0 || fullLength <= 0 || fullEnd > scriptText.Length)
            {
                AddRejected(
                    diagnostics,
                    DynamicSqlDiagnosticCodes.SourceCorrespondenceFailure,
                    "The parsed procedure body has invalid source offsets.");
                return null;
            }

            var requestedStart = procedureInfo.BodyStartOffset;
            var requestedLength = procedureInfo.BodyLength;
            var requestedEnd = requestedStart + requestedLength;
            var bodySpanMatches = requestedStart == fullStart &&
                                  requestedLength == fullLength;

            if (!bodySpanMatches)
            {
                if (IsContiguousStatementSubset(
                        bodyStatements,
                        requestedStart,
                        requestedEnd))
                {
                    AddManualReview(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.StatementOutsideBody,
                        "The supplied body span selects only part of the procedure body. Initial Mode A supports only the complete procedure body; partial-body generation requires manual review.");
                }
                else
                {
                    AddRejected(
                        diagnostics,
                        DynamicSqlDiagnosticCodes.SourceCorrespondenceFailure,
                        $"Body span mismatch: supplied [{requestedStart}, {requestedLength}] does not match the complete procedure body [{fullStart}, {fullLength}].");
                    return null;
                }
            }

            var statementsOutsideBody = allTopLevelStatements
                .Where(statement => !ReferenceEquals(statement, procedure))
                .ToList();

            if (statementsOutsideBody.Count != 0)
            {
                AddManualReview(
                    diagnostics,
                    DynamicSqlDiagnosticCodes.StatementOutsideBody,
                    "OriginalScript contains executable statements outside the single stored procedure body; no statement may observe or mutate the body scope outside the dynamic batch.",
                    sourceOffset: statementsOutsideBody[0].StartOffset);
            }

            if (procedureInfo.SchemaName != null &&
                procedureInfo.SchemaName.Length == 0)
            {
                AddRejected(
                    diagnostics,
                    DynamicSqlDiagnosticCodes.ProcedureMetadataInvalid,
                    "Procedure schema name must not be empty when supplied.");
                return null;
            }

            var header = scriptText[..fullStart];
            var body = scriptText.Substring(fullStart, fullLength);
            var suffix = scriptText[(fullStart + fullLength)..];

            var index = BuildIndex(script, bodyStatements);

            return new DynamicSqlSourceInfo
            {
                OriginalScript = scriptText,
                Script = script,
                Procedure = procedure,
                BodyStatementList = statementList,
                BodyStatements = bodyStatements,
                StatementsOutsideBody = statementsOutsideBody,
                ProcedureParameters = procedure.Parameters?.ToList()
                    ?? new List<ProcedureParameter>(),
                Header = header,
                Body = body,
                Suffix = suffix,
                FullBodyStartOffset = fullStart,
                FullBodyLength = fullLength,
                BodySpanMatchesCompleteBody = bodySpanMatches,
                AstIndex = index
            };
        }

        private static bool IsAcceptedProcedureType(ProcedureStatementBody procedure)
            => procedure is CreateProcedureStatement
                or CreateOrAlterProcedureStatement
                or AlterProcedureStatement;

        private static bool IsContiguousStatementSubset(
            IReadOnlyList<TSqlStatement> statements,
            int start,
            int end)
        {
            if (start < 0 || end <= start)
                return false;

            var coversAtLeastOne = false;

            foreach (var statement in statements)
            {
                var statementStart = statement.StartOffset;
                var statementEnd = statement.StartOffset + statement.FragmentLength;

                if (statementStart >= start && statementEnd <= end)
                {
                    coversAtLeastOne = true;
                    continue;
                }

                if (statementEnd > start && statementStart < end)
                    return false;
            }

            if (!coversAtLeastOne)
                return false;

            var firstSelected = statements
                .FirstOrDefault(s => s.StartOffset >= start &&
                                     s.StartOffset + s.FragmentLength <= end);
            var lastSelected = statements
                .LastOrDefault(s => s.StartOffset >= start &&
                                    s.StartOffset + s.FragmentLength <= end);

            return firstSelected != null &&
                   lastSelected != null &&
                   firstSelected.StartOffset == start &&
                   lastSelected.StartOffset + lastSelected.FragmentLength == end;
        }

        private static DynamicSqlAstIndex BuildIndex(
            TSqlScript script,
            IReadOnlyList<TSqlStatement> bodyStatements)
        {
            var index = new DynamicSqlAstIndex();
            script.Accept(new IndexVisitor(index));

            foreach (var statement in bodyStatements)
            {
                statement.Accept(new BodyDeclarationVisitor(index));
            }

            return index;
        }

        private sealed class IndexVisitor : TSqlFragmentVisitor
        {
            private readonly DynamicSqlAstIndex _index;

            public IndexVisitor(DynamicSqlAstIndex index)
            {
                _index = index;
            }

            public override void Visit(TSqlFragment node)
            {
                switch (node)
                {
                    case VariableReference variable:
                        if (!string.IsNullOrWhiteSpace(variable.Name))
                        {
                            _index.VariableReferences.Add(
                                new VariableReferenceSpan(
                                    variable.Name,
                                    variable.StartOffset,
                                    variable.FragmentLength));
                        }
                        break;

                    case BooleanExpression booleanExpression:
                        _index.BooleanExpressions.Add(
                            new ExpressionSpan(
                                booleanExpression.StartOffset,
                                booleanExpression.FragmentLength,
                                booleanExpression.GetType().Name));
                        break;

                    case QuerySpecification query:
                        _index.QueryRoots.Add(
                            new QueryRootSpan(
                                query.StartOffset,
                                query.FragmentLength,
                                SqlQueryScopeKind.Select));
                        break;

                    case UpdateSpecification update:
                        _index.QueryRoots.Add(
                            new QueryRootSpan(
                                update.StartOffset,
                                update.FragmentLength,
                                SqlQueryScopeKind.Update));
                        break;

                    case DeleteSpecification delete:
                        _index.QueryRoots.Add(
                            new QueryRootSpan(
                                delete.StartOffset,
                                delete.FragmentLength,
                                SqlQueryScopeKind.Delete));
                        break;
                }

                base.Visit(node);
            }
        }

        private sealed class BodyDeclarationVisitor : TSqlFragmentVisitor
        {
            private readonly DynamicSqlAstIndex _index;

            public BodyDeclarationVisitor(DynamicSqlAstIndex index)
            {
                _index = index;
            }

            public override void Visit(TSqlFragment node)
            {
                switch (node)
                {
                    case ProcedureParameter:
                        break;

                    case DeclareVariableElement declaration:
                        if (!string.IsNullOrWhiteSpace(declaration.VariableName?.Value))
                        {
                            _index.BodyDeclarations.Add(
                                new BodyDeclarationSpan(
                                    declaration.VariableName.Value,
                                    SqlParameterKind.LocalVariable,
                                    declaration.DataType == null
                                        ? null
                                        : DynamicSqlSourceCorrespondence
                                            .GenerateFragmentText(declaration.DataType),
                                    declaration.StartOffset,
                                    declaration.FragmentLength,
                                    declaration is ProcedureParameter pp &&
                                    pp.Modifier == ParameterModifier.Output));
                        }
                        break;

                    case DeclareTableVariableStatement tableVariable:
                        if (!string.IsNullOrWhiteSpace(tableVariable.Body?.VariableName?.Value))
                        {
                            _index.BodyDeclarations.Add(
                                new BodyDeclarationSpan(
                                    tableVariable.Body.VariableName.Value,
                                    SqlParameterKind.TableVariable,
                                    "TABLE",
                                    tableVariable.Body.StartOffset,
                                    tableVariable.Body.FragmentLength,
                                    IsOutput: false));
                        }
                        break;
                }

                base.Visit(node);
            }
        }

        private static void AddRejected(
            ICollection<DynamicSqlGenerationDiagnostic> diagnostics,
            string code,
            string message,
            int? sourceOffset = null)
        {
            diagnostics.Add(new DynamicSqlGenerationDiagnostic
            {
                Code = code,
                Kind = DynamicSqlDiagnosticKind.Validation,
                Severity = DynamicSqlDiagnosticSeverity.Error,
                Message = message,
                SourceOffset = sourceOffset,
                RequiresManualReview = false
            });
        }

        private static void AddManualReview(
            ICollection<DynamicSqlGenerationDiagnostic> diagnostics,
            string code,
            string message,
            int? sourceOffset = null,
            string? constructName = null)
        {
            diagnostics.Add(new DynamicSqlGenerationDiagnostic
            {
                Code = code,
                Kind = DynamicSqlDiagnosticKind.ManualReview,
                Severity = DynamicSqlDiagnosticSeverity.Error,
                Message = message,
                SourceOffset = sourceOffset,
                ConstructName = constructName,
                RequiresManualReview = true
            });
        }
    }
}
