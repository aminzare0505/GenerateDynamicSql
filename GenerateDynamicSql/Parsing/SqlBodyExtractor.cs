using GenerateDynamicSql.Models;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using System.Linq;

namespace GenerateDynamicSql.Parsing
{
    public sealed class SqlBodyExtractor
    {
        public string Extract(TSqlFragment fragment, string originalScript)
        {
            ArgumentNullException.ThrowIfNull(fragment);
            ArgumentException.ThrowIfNullOrWhiteSpace(originalScript);

            if (fragment is not TSqlScript script)
                throw new ArgumentException(
                    "Expected a TSqlScript fragment.",
                    nameof(fragment));

            var procedures = script.Batches
                .SelectMany(batch => batch.Statements)
                .OfType<ProcedureStatementBody>()
                .ToList();

            if (procedures.Count == 0)
            {
                // Standalone SQL: no procedure wrapper to extract.
                return originalScript.Trim();
            }

            if (procedures.Count != 1)
            {
                throw new NotSupportedException(
                    "Only one stored procedure per input script is supported.");
            }

            var statementList = procedures[0].StatementList;

            if (statementList is null || statementList.Statements.Count == 0)
                return string.Empty;

            var statements = statementList.Statements;

            var first = statements[0];
            var last = statements[^1];

            var start = first.StartOffset;
            var end = last.StartOffset + last.FragmentLength;

            if (start < 0 || end > originalScript.Length || start >= end)
            {
                throw new InvalidOperationException(
                    "Invalid statement boundaries returned by ScriptDom.");
            }

            return originalScript[start..end].Trim();
        }

        public SqlBodyExtractionResult ExtractWithRange(
    TSqlFragment fragment,
    string originalScript)
        {
            if (fragment is not TSqlScript script)
                throw new InvalidOperationException("Invalid SQL script.");

            var procedureBody = script.Batches
                .SelectMany(batch => batch.Statements)
                .OfType<ProcedureStatementBody>()
                .FirstOrDefault();

            if (procedureBody == null)
                throw new InvalidOperationException(
                    "Stored procedure body not found.");

            var statements = procedureBody.StatementList.Statements;

            if (statements.Count == 0)
                throw new InvalidOperationException(
                    "Stored procedure body is empty.");

            var firstStatement = statements[0];
            var lastStatement = statements[statements.Count - 1];

            var startOffset = firstStatement.StartOffset;

            var endOffset =
                lastStatement.StartOffset + lastStatement.FragmentLength;

            var length = endOffset - startOffset;

            return new SqlBodyExtractionResult
            {
                SqlBody = originalScript.Substring(startOffset, length),
                StartOffset = startOffset,
                Length = length
            };
        }

        public SqlBodyExtractionResult ExtractWithRangeOld(
   TSqlFragment fragment,
   string originalScript)
        {
            if (fragment is not TSqlScript script)
                throw new InvalidOperationException("Invalid SQL script.");

            var procedureBody = script.Batches
                .SelectMany(batch => batch.Statements)
                .Select(statement => statement switch
                {
                    CreateProcedureStatement create => create.StatementList,
                    AlterProcedureStatement alter => alter.StatementList,
                    _ => null
                })
                .FirstOrDefault(body => body != null);

            if (procedureBody == null)
                throw new InvalidOperationException(
                    "Stored procedure body not found.");

            var statements = procedureBody.Statements;

            if (statements.Count == 0)
                throw new InvalidOperationException(
                    "Stored procedure body is empty.");

            var firstStatement = statements[0];
            var lastStatement = statements[statements.Count - 1];

            var startOffset = firstStatement.StartOffset;

            var endOffset =
                lastStatement.StartOffset + lastStatement.FragmentLength;

            var length = endOffset - startOffset;

            return new SqlBodyExtractionResult
            {
                SqlBody = originalScript.Substring(startOffset, length),
                StartOffset = startOffset,
                Length = length
            };
        }
        //    public SqlBodyExtractionResult ExtractWithRange(
        //ProcedureStatementBody procedureBody,
        //string originalScript)
        //    {
        //        var statements = procedureBody.StatementList.Statements;

        //        if (statements.Count == 0)
        //        {
        //            throw new InvalidOperationException(
        //                "Stored procedure body is empty.");
        //        }

        //        var firstStatement = statements[0];
        //        var lastStatement = statements[statements.Count - 1];

        //        var startOffset = firstStatement.StartOffset;

        //        var endOffset =
        //            lastStatement.StartOffset + lastStatement.FragmentLength;

        //        var length = endOffset - startOffset;

        //        return new SqlBodyExtractionResult
        //        {
        //            SqlBody = originalScript.Substring(startOffset, length),
        //            StartOffset = startOffset,
        //            Length = length
        //        };
        //    }
    }
}
