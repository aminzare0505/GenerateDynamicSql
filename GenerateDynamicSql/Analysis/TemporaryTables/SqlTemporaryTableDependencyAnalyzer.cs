using GenerateDynamicSql.Models.TemporaryTableAnalysis;
using GenerateDynamicSql.Models.TemporaryTableAnalysis.Results;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace GenerateDynamicSql.Analysis.TemporaryTables;



/// <summary>
/// Analyzes dependencies between SQL temporary tables.
/// </summary>
public sealed class SqlTemporaryTableDependencyAnalyzer
{
    /// <summary>
    /// Analyzes temporary table dependencies in the specified SQL fragment.
    /// </summary>
    /// <param name="fragment">The SQL fragment to analyze.</param>
    /// <returns>The dependency analysis result.</returns>
    public SqlTemporaryTableDependencyAnalysisResult Analyze(
        TSqlFragment fragment)
    {
        ArgumentNullException.ThrowIfNull(fragment);

        var visitor = new DependencyVisitor();

        fragment.Accept(visitor);

        return new SqlTemporaryTableDependencyAnalysisResult
        {
            Dependencies = visitor.Dependencies
        };
    }

    /// <summary>
    /// Visits SQL fragments and discovers temporary table dependencies.
    /// </summary>
    private sealed class DependencyVisitor : TSqlFragmentVisitor
    {
        public List<SqlTemporaryTableDependency> Dependencies { get; }
            = new();

        /// <summary>
        /// Visits SELECT statements and identifies SELECT INTO dependencies.
        /// </summary>
        /// <param name="node">The SELECT statement being visited.</param>
        public override void ExplicitVisit(SelectStatement node)
        {
            if (node.Into != null)
            {
                var dependentTable = GetTemporaryTableName(node.Into);

                if (dependentTable != null)
                {
                    var sourceVisitor = new SourceTableVisitor();

                    node.Accept(sourceVisitor);

                    foreach (var sourceTable in sourceVisitor.Tables)
                    {
                        if (string.Equals(
                            dependentTable,
                            sourceTable,
                            StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        Dependencies.Add(new SqlTemporaryTableDependency
                        {
                            DependentTable = dependentTable,
                            SourceTable = sourceTable,
                            DependencyType =
                                SqlTemporaryTableDependencyType.SelectInto,
                            StartOffset = node.StartOffset
                        });
                    }
                }
            }

            base.ExplicitVisit(node);
        }
        /// <summary>
        /// Visits INSERT statements and identifies INSERT SELECT dependencies.
        /// </summary>
        /// <param name="node">The INSERT statement being visited.</param>
        public override void ExplicitVisit(InsertStatement node)
        {
            var target = node.InsertSpecification.Target
                as NamedTableReference;

            var dependentTable = target is null
                ? null
                : GetTemporaryTableName(target.SchemaObject);

            if (dependentTable != null &&
                node.InsertSpecification.InsertSource != null)
            {
                var sourceVisitor = new SourceTableVisitor();

                node.InsertSpecification.InsertSource.Accept(sourceVisitor);

                foreach (var sourceTable in sourceVisitor.Tables)
                {
                    if (string.Equals(
                        dependentTable,
                        sourceTable,
                        StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    Dependencies.Add(new SqlTemporaryTableDependency
                    {
                        DependentTable = dependentTable,
                        SourceTable = sourceTable,
                        DependencyType =
                            SqlTemporaryTableDependencyType.InsertSelect,
                        StartOffset = node.StartOffset
                    });
                }
            }

            base.ExplicitVisit(node);
        }
        /// <summary>
        /// Visits UPDATE statements and identifies temporary table dependencies.
        /// </summary>
        /// <param name="node">The UPDATE statement being visited.</param>
        /// <summary>
        /// Visits UPDATE statements and identifies temporary table dependencies.
        /// </summary>
        /// <param name="node">The UPDATE statement being visited.</param>
        public override void ExplicitVisit(UpdateStatement node)
        {
            var specification = node.UpdateSpecification;

            var fromClause = specification?.FromClause;

            var dependentTable = ResolveUpdateTarget(
                specification?.Target,
                fromClause);

            if (dependentTable != null && fromClause != null)
            {
                var sourceVisitor = new SourceTableVisitor();

                fromClause.Accept(sourceVisitor);

                foreach (var sourceTable in sourceVisitor.Tables)
                {
                    if (string.Equals(
                        dependentTable,
                        sourceTable,
                        StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    Dependencies.Add(new SqlTemporaryTableDependency
                    {
                        DependentTable = dependentTable,
                        SourceTable = sourceTable,
                        DependencyType =
                            SqlTemporaryTableDependencyType.Update,
                        StartOffset = node.StartOffset
                    });
                }
            }

            base.ExplicitVisit(node);
        }
        /// <summary>
        /// Visits DELETE statements and identifies temporary table dependencies.
        /// </summary>
        /// <param name="node">The DELETE statement being visited.</param>
        public override void ExplicitVisit(DeleteStatement node)
        {
            var specification = node.DeleteSpecification;

            var fromClause = specification?.FromClause;

            var dependentTable = ResolveUpdateTarget(
                specification?.Target,
                fromClause);

            if (dependentTable != null && fromClause != null)
            {
                var sourceVisitor = new SourceTableVisitor();

                fromClause.Accept(sourceVisitor);

                foreach (var sourceTable in sourceVisitor.Tables)
                {
                    if (string.Equals(
                        dependentTable,
                        sourceTable,
                        StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    Dependencies.Add(new SqlTemporaryTableDependency
                    {
                        DependentTable = dependentTable,
                        SourceTable = sourceTable,
                        DependencyType =
                            SqlTemporaryTableDependencyType.Delete,
                        StartOffset = node.StartOffset
                    });
                }
            }

            base.ExplicitVisit(node);
        }
        /// <summary>
        /// Visits MERGE statements and identifies temporary table dependencies.
        /// </summary>
        /// <param name="node">The MERGE statement being visited.</param>
        public override void ExplicitVisit(MergeStatement node)
        {
            var specification = node.MergeSpecification;

            var target = specification?.Target as NamedTableReference;

            var dependentTable = target is null
                ? null
                : GetTemporaryTableName(target.SchemaObject);

            var sourceReference = specification?.TableReference;

            if (dependentTable != null && sourceReference != null)
            {
                var sourceVisitor = new SourceTableVisitor();

                sourceReference.Accept(sourceVisitor);

                foreach (var sourceTable in sourceVisitor.Tables)
                {
                    if (string.Equals(
                        dependentTable,
                        sourceTable,
                        StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    Dependencies.Add(new SqlTemporaryTableDependency
                    {
                        DependentTable = dependentTable,
                        SourceTable = sourceTable,
                        DependencyType =
                            SqlTemporaryTableDependencyType.Merge,
                        StartOffset = node.StartOffset
                    });
                }
            }

            base.ExplicitVisit(node);
        }
        /// <summary>
        /// Resolves the actual target table of an UPDATE statement.
        /// </summary>
        /// <param name="target">The target table reference.</param>
        /// <param name="fromClause">The FROM clause of the UPDATE statement.</param>
        /// <returns>The resolved temporary table name, or null if not found.</returns>
        /// <summary>
        /// Resolves the actual temporary table targeted by an UPDATE statement.
        /// </summary>
        /// <param name="target">The target table reference.</param>
        /// <param name="fromClause">The UPDATE FROM clause.</param>
        /// <returns>The resolved temporary table name, or null if not found.</returns>
        private static string? ResolveUpdateTarget(
            TableReference? target,
            FromClause? fromClause)
        {
            if (target is not NamedTableReference targetTable ||
                fromClause == null)
            {
                return null;
            }

            var targetName = targetTable.SchemaObject?.BaseIdentifier?.Value;

            if (string.IsNullOrWhiteSpace(targetName))
                return null;

            var visitor = new SourceTableVisitor();

            fromClause.Accept(visitor);

            foreach (var table in visitor.TableReferences)
            {
                if (string.Equals(
                    table.Alias,
                    targetName,
                    StringComparison.OrdinalIgnoreCase))
                {
                    return table.Name;
                }
            }

            return null;
        }

        /// <summary>
        /// Extracts the name of a temporary table from a schema object name.
        /// </summary>
        /// <param name="schemaObject">The schema object name.</param>
        /// <returns>The temporary table name, or null if it is not a temporary table.</returns>
        private static string? GetTemporaryTableName(
            SchemaObjectName? schemaObject)
        {
            if (schemaObject?.Identifiers.Count != 1)
                return null;

            var name = schemaObject.BaseIdentifier?.Value;

            return !string.IsNullOrWhiteSpace(name) &&
                   name.StartsWith("#", StringComparison.Ordinal)
                ? name
                : null;
        }

        /// <summary>
        /// Visits table references and collects temporary table names.
        /// </summary>
        /// <summary>
        /// Visits table references and collects temporary table information.
        /// </summary>
        private sealed class SourceTableVisitor : TSqlFragmentVisitor
        {
            private readonly HashSet<string> _tables =
                new(StringComparer.OrdinalIgnoreCase);

            private readonly List<SourceTableReference> _tableReferences = new();

            public IReadOnlyCollection<string> Tables => _tables;

            public IReadOnlyCollection<SourceTableReference> TableReferences =>
                _tableReferences;

            /// <summary>
            /// Visits named table references.
            /// </summary>
            /// <param name="node">The table reference being visited.</param>
            public override void ExplicitVisit(NamedTableReference node)
            {
                var name = GetTemporaryTableName(node.SchemaObject);

                if (name != null)
                {
                    _tables.Add(name);

                    _tableReferences.Add(new SourceTableReference
                    {
                        Name = name,
                        Alias = node.Alias?.Value,
                        SchemaObject = node.SchemaObject
                    });
                }

                base.ExplicitVisit(node);
            }
        }
        /// <summary>
        /// Represents a table reference discovered in a SQL statement.
        /// </summary>
        private sealed class SourceTableReference
        {
            public required string Name { get; init; }

            public string? Alias { get; init; }

            public required SchemaObjectName SchemaObject { get; init; }
        }
    }
}
