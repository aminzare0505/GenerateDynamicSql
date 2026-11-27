
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace GenerateDynamicSql.Parsing; 
public sealed class SqlReturnStatementDetector
{
    public bool ContainsReturn(string sqlBody)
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
                string.Join(
                    "; ",
                    errors.Select(e => e.Message)));
        }

        var visitor = new ReturnStatementVisitor();

        fragment.Accept(visitor);

        return visitor.HasReturn;
    }

    private sealed class ReturnStatementVisitor : TSqlFragmentVisitor
    {
        public bool HasReturn { get; private set; }

        public override void ExplicitVisit(ReturnStatement node)
        {
            HasReturn = true;
        }
    }
} 
