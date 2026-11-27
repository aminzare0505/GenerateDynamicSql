
using Microsoft.SqlServer.TransactSql.ScriptDom;
using System.Text; 

namespace GenerateDynamicSql.Parsing;

public sealed class SqlReturnStatementRewriter
{
    //private const string ReturnVariable = "@__GeneratedReturnValue";

    public string Rewrite(string sqlBody, string returnVariable)
    {
        if (string.IsNullOrWhiteSpace(sqlBody))
            throw new ArgumentException(
                "SQL body cannot be empty.",
                nameof(sqlBody));

        var parser = new TSql160Parser(
            initialQuotedIdentifiers: true);

        using var reader = new StringReader(sqlBody);

        var fragment = parser.Parse(reader, out var errors);

        if (errors.Count > 0)
        {
            throw new InvalidOperationException(
                "Could not analyze RETURN statements: " +
                string.Join("; ", errors.Select(e => e.Message)));
        }

        var visitor = new ReturnStatementVisitor();

        fragment.Accept(visitor);

        if (visitor.Statements.Count == 0)
            return sqlBody;

        //var replacements = visitor.Statements
        //    .Select(statement =>
        //    {
        //        var start = statement.StartOffset;

        //        if (statement.Expression == null)
        //        {
        //            return new Replacement(
        //                start,
        //                6,
        //                $"SET {ReturnVariable} = 0; RETURN");
        //        }

        //        var expression = statement.Expression;

        //        var expressionText = sqlBody.Substring(
        //            expression.StartOffset,
        //            expression.FragmentLength);

        //        var length =
        //            expression.StartOffset +
        //            expression.FragmentLength -
        //            start;

        //        return new Replacement(
        //            start,
        //            length,
        //            $"SET {ReturnVariable} = {expressionText}; RETURN");
        //    })
        //    .OrderByDescending(x => x.Start)
        //    .ToList();
        var replacements = visitor.Statements
            .Select(statement =>
            {
                var start = statement.StartOffset;
                var length = statement.FragmentLength;

                if (statement.Expression == null)
                {
                    return new Replacement(
                        start,
                        length,
                        "BEGIN " +
                        $"SET {returnVariable} = 0; " +
                        "RETURN; " +
                        "END");
                }

                var expression = statement.Expression;

                var expressionText = sqlBody.Substring(
                    expression.StartOffset,
                    expression.FragmentLength);

                return new Replacement(
                    start,
                    length,
                    "BEGIN " +
                  $"SET {returnVariable} = {expressionText}; " +
                    "RETURN; " +
                    "END");
            })
            .OrderByDescending(x => x.Start)
            .ToList();
        var result = new StringBuilder(sqlBody);

        foreach (var replacement in replacements)
        {
            result.Remove(replacement.Start, replacement.Length);

            result.Insert(
                replacement.Start,
                replacement.Text);
        }

        return result.ToString();
    }

    private sealed class ReturnStatementVisitor : TSqlFragmentVisitor
    {
        public List<ReturnStatement> Statements { get; } = new();

        public override void ExplicitVisit(ReturnStatement node)
        {
            Statements.Add(node);
        }
    }

    private sealed record Replacement(
        int Start,
        int Length,
        string Text);
}
