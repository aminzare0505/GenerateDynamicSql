using GenerateDynamicSql.Models;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Parsing;

public sealed class SqlVariableDiscovery
{
    public SqlVariableDiscoveryResult Discover(TSqlFragment fragment)
    {
        ArgumentNullException.ThrowIfNull(fragment);

        var visitor = new VariableVisitor();
        fragment.Accept(visitor);

        var localVariables = visitor.Declarations
            .Select(x => new SqlLocalVariable
            {
                Name = x.VariableName.Value,
                DataType = GenerateDataType(x.DataType)
            })
            .ToList();

        var declaredNames = localVariables
            .Select(x => x.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var referencedNames = visitor.References
            .Where(name => !name.StartsWith("@@", StringComparison.Ordinal))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var unresolved = referencedNames
            .Where(name => !declaredNames.Contains(name))
            .ToList();

        return new SqlVariableDiscoveryResult
        {
            LocalVariables = localVariables,
            ReferencedVariables = referencedNames,
            UnresolvedVariables = unresolved
        };
    }

    private static string GenerateDataType(DataTypeReference dataType)
    {
        var generator = new Sql160ScriptGenerator();
        generator.GenerateScript(dataType, out var result);

        return result;
    }

    private sealed class VariableVisitor : TSqlFragmentVisitor
    {
        public List<DeclareVariableElement> Declarations { get; } = [];

        public List<string> References { get; } = [];

        public override void ExplicitVisit(DeclareVariableStatement node)
        {
            Declarations.AddRange(node.Declarations);
            base.ExplicitVisit(node);
        }

        public override void ExplicitVisit(VariableReference node)
        {
            References.Add(node.Name);
            base.ExplicitVisit(node);
        }
    }
}