# Classes and Types in This Project Directory

Classes are grouped by their source directory. Descriptions and source code are in separate sections.

## File: `Analysis/TemporaryTables/SqlTemporaryTableAnalyzer.cs`

### Types

- `class` `SqlTemporaryTableAnalyzer`
- `class` `TemporaryTableVisitor`
- `class` `AliasTableReferenceVisitor`
- `class` `TemporaryTableState`

### Source code

```cs
using GenerateDynamicSql.Models;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace GenerateDynamicSql.Analysis.TemporaryTables;


/// <summary>
/// Analyzes temporary table declarations, references,
/// and removal statements in a SQL Server script.
/// </summary>
public sealed class SqlTemporaryTableAnalyzer
{
    /// <summary>
    /// Analyzes a parsed SQL fragment and discovers temporary tables.
    /// </summary>
    /// <param name="fragment">The parsed SQL fragment.</param>
    /// <returns>The temporary table analysis result.</returns>
    public SqlTemporaryTableAnalysisResult Analyze(
        TSqlFragment fragment)
    {
        ArgumentNullException.ThrowIfNull(fragment);

        var visitor = new TemporaryTableVisitor();

        fragment.Accept(visitor);

        var tables = visitor.Tables
     .Select(item => new SqlTemporaryTableInfo
     {
         Name = item.Key,
         IsGlobal = item.Key.StartsWith(
             "##",
             StringComparison.Ordinal),

         ReferenceCount = item.Value.ReferenceCount,
         IsCreated = item.Value.IsCreated,
         IsDropped = item.Value.IsDropped
     })
     .ToArray();


        return new SqlTemporaryTableAnalysisResult
        {
            Tables = tables,

            Events = visitor.Events
        .OrderBy(item => item.StartOffset)
        .ToArray()
        };
    }

    /// <summary>
    /// Visits SQL AST nodes and collects temporary table information.
    /// </summary>
    private sealed class TemporaryTableVisitor : TSqlFragmentVisitor
    {
        /// <summary>
        /// Stores temporary table information using case-insensitive names.
        /// </summary>
        internal Dictionary<string, TemporaryTableState> Tables { get; }
      = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>
        /// Processes SELECT INTO statements.
        /// </summary>
        /// <param name="node">The SELECT statement.</param>
        public override void ExplicitVisit(SelectStatement node)
        {
            var previousOperation = _currentOperation;

            try
            {
                // Every SELECT statement must be identified as Select.
                _currentOperation = SqlTemporaryTableOperationType.Select;

                if (node.Into != null)
                {
                    var name = GetTemporaryTableName(node.Into);

                    if (name != null)
                    {
                        var table = GetOrCreate(name);
                        table.IsCreated = true;

                        AddEvent(
                            name,
                            SqlTemporaryTableEventType.SelectInto,
                            node,
                            operationType: SqlTemporaryTableOperationType.Select);
                    }
                }

                base.ExplicitVisit(node);
            }
            finally
            {
                _currentOperation = previousOperation;
            }
        }
        //public override void ExplicitVisit(SelectStatement node)
        //{
        //    var previousOperation = _currentOperation;
        //    try
        //    {
        //        if (node.Into != null)
        //        {
        //            var name = GetTemporaryTableName(node.Into);

        //            if (name != null)
        //            {
        //                _currentOperation = SqlTemporaryTableOperationType.Select;
        //                var table = GetOrCreate(name);
        //                table.IsCreated = true;

        //                AddEvent(
        //                    name,
        //                    SqlTemporaryTableEventType.SelectInto,
        //                    node);
        //            }
        //        }

        //        base.ExplicitVisit(node);
        //    }
        //    finally
        //    {
        //        _currentOperation = previousOperation;
        //    }
        //}
        /// <summary>
        /// Stores lifecycle events discovered during AST traversal.
        /// </summary>
        public List<SqlTemporaryTableEvent> Events { get; }
            = new();
        /// <summary>
        /// Registers a lifecycle event for a temporary table.
        /// </summary>
        /// <param name="name">The temporary table name.</param>
        /// <param name="eventType">The lifecycle event type.</param>
        /// <param name="fragment">The AST fragment associated with the event.</param>
        /// <param name="isIfExists">Indicates whether the statement uses IF EXISTS.</param>
     private void AddEvent(
        string name,
        SqlTemporaryTableEventType eventType,
    TSqlFragment fragment,
    bool isIfExists = false,
    SqlTemporaryTableOperationType operationType =
        SqlTemporaryTableOperationType.Unknown)
{
    Events.Add(new SqlTemporaryTableEvent
    {
            TableName = name,
        EventType = eventType,
        StartOffset = fragment.StartOffset,
        FragmentLength = fragment.FragmentLength,
        IsIfExists = isIfExists,
        OperationType = operationType
        });
}
    //private void AddEvent(
    //    string name,
    //    SqlTemporaryTableEventType eventType,
    //    TSqlFragment fragment,
    //    bool isIfExists = false)
    //{
    //    Events.Add(new SqlTemporaryTableEvent
    //    {
    //        TableName = name,
    //        EventType = eventType,
    //        StartOffset = fragment.StartOffset,
    //        FragmentLength = fragment.FragmentLength,
    //        IsIfExists = isIfExists
    //    });
    //}
    /// <summary>
    /// Processes CREATE TABLE statements.
    /// </summary>
    /// <param name="node">The CREATE TABLE statement.</param>
    public override void ExplicitVisit(CreateTableStatement node)
        {
            if (node.SchemaObjectName != null)
            {
                var name = GetTemporaryTableName(node.SchemaObjectName);

                if (name != null)
                {
                    var table = GetOrCreate(name);
                    table.IsCreated = true;

                    AddEvent(
                        name,
                        SqlTemporaryTableEventType.Create,
                        node);
                }
            }

            base.ExplicitVisit(node);
        }
        /// <summary>
        /// Visits an INSERT statement and registers its temporary table target.
        /// </summary>
        /// <param name="node">The INSERT statement being visited.</param>
        public override void ExplicitVisit(InsertStatement node)
        {
            var target = node.InsertSpecification?.Target;

            if (target is NamedTableReference namedTable)
            {
                var name = GetTemporaryTableName(namedTable.SchemaObject);

                if (name != null)
                {
                    var table = GetOrCreate(name);
                    table.ReferenceCount++;
                    _registeredReferenceOffsets.Add(namedTable.StartOffset);
                    AddEvent(
                        name,
                        SqlTemporaryTableEventType.Reference,
                        namedTable,
                        operationType: SqlTemporaryTableOperationType.Insert);
                }
            }

            base.ExplicitVisit(node);
        }
        //public override void ExplicitVisit(CreateTableStatement node)
        //{
        //    if (node.SchemaObjectName != null)
        //    {
        //        var name = GetTemporaryTableName(
        //            node.SchemaObjectName);

        //        if (name != null)
        //        {
        //            var table = GetOrCreate(name);
        //            table.IsCreated = true;
        //        }
        //    }

        //    base.ExplicitVisit(node);
        //}

        /// <summary>
        /// Processes DROP TABLE statements.
        /// </summary>
        /// <param name="node">The DROP TABLE statement.</param>
        public override void ExplicitVisit(DropTableStatement node)
        {
            foreach (var tableReference in node.Objects)
            {
                var name = GetTemporaryTableName(tableReference);

                if (name != null)
                {
                    var table = GetOrCreate(name);
                    table.IsDropped = true;

                    AddEvent(
    name,
    SqlTemporaryTableEventType.Drop,
    node,
    node.IsIfExists);
                }
            }

            base.ExplicitVisit(node);
        }
        /// <summary>
        /// Visits the SELECT source of an INSERT statement.
        /// </summary>
        /// <param name="node">The SELECT insert source being visited.</param>
        public override void ExplicitVisit(SelectInsertSource node)
        {
            var previousOperation = _currentOperation;

            try
            {
                _currentOperation = SqlTemporaryTableOperationType.Select;

                base.ExplicitVisit(node);
            }
            finally
            {
                _currentOperation = previousOperation;
            }
        }
         
        /// <summary>
        /// Visits an UPDATE statement and registers its temporary table target.
        /// </summary>
        /// <param name="node">The UPDATE statement being visited.</param>
        public override void ExplicitVisit(UpdateStatement node)
        {
            var targetTable = ResolveModificationTarget(
     node.UpdateSpecification?.Target,
     node.UpdateSpecification?.FromClause); 
            
            if (targetTable != null)
            {
                var name = GetTemporaryTableName(targetTable.SchemaObject);

                if (name != null &&
                    _registeredReferenceOffsets.Add(targetTable.StartOffset))
                {
                    var table = GetOrCreate(name);
                    table.ReferenceCount++;

                    AddEvent(
                        name,
                        SqlTemporaryTableEventType.Reference,
                        targetTable,
                        operationType: SqlTemporaryTableOperationType.Update);
                }
            }

            base.ExplicitVisit(node);
        }
        /// <summary>
        /// Visits a DELETE statement and registers its temporary table target.
        /// </summary>
        /// <param name="node">The DELETE statement being visited.</param>
        public override void ExplicitVisit(DeleteStatement node)
        {
            var targetTable = ResolveModificationTarget(
                node.DeleteSpecification?.Target,
                node.DeleteSpecification?.FromClause);

            if (targetTable != null)
            {
                var name = GetTemporaryTableName(targetTable.SchemaObject);

                if (name != null &&
                    _registeredReferenceOffsets.Add(targetTable.StartOffset))
                {
                    var table = GetOrCreate(name);
                    table.ReferenceCount++;

                    AddEvent(
                        name,
                        SqlTemporaryTableEventType.Reference,
                        targetTable,
                        operationType: SqlTemporaryTableOperationType.Delete);
                }
            }

            base.ExplicitVisit(node);
        }
        /// <summary>
        /// Visits a MERGE statement and registers its temporary table target.
        /// </summary>
        /// <param name="node">The MERGE statement being visited.</param>
        public override void ExplicitVisit(MergeStatement node)
        {
            var previousOperation = _currentOperation;

            try
            {
                _currentOperation = SqlTemporaryTableOperationType.Merge;

                var target = node.MergeSpecification?.Target;

                if (target is NamedTableReference targetTable)
                {
                    var name = GetTemporaryTableName(targetTable.SchemaObject);

                    if (name != null &&
                        _registeredReferenceOffsets.Add(targetTable.StartOffset))
                    {
                        var table = GetOrCreate(name);
                        table.ReferenceCount++;

                        AddEvent(
                            name,
                            SqlTemporaryTableEventType.Reference,
                            targetTable,
                            operationType: SqlTemporaryTableOperationType.Merge);
                    }
                }

                base.ExplicitVisit(node);
            }
            finally
            {
                _currentOperation = previousOperation;
            }
        }
        /// <summary>
        /// Resolves the actual table reference used as a modification target.
        /// </summary>
        /// <param name="target">The modification target.</param>
        /// <param name="fromClause">The optional FROM clause.</param>
        /// <returns>
        /// The matching table reference, or null if the target cannot be resolved.
        /// </returns>
        private NamedTableReference? ResolveModificationTarget(
            TableReference? target,
            FromClause? fromClause)
        {
            if (target is not NamedTableReference targetTable)
                return null;

            // Direct table target.
            var directName = GetTemporaryTableName(targetTable.SchemaObject);

            if (directName != null)
                return targetTable;

            // Resolve alias-based targets such as DELETE p FROM #Products p.
            var targetIdentifier =
                targetTable.SchemaObject?.BaseIdentifier?.Value;

            if (string.IsNullOrWhiteSpace(targetIdentifier) || fromClause == null)
                return null;

            var visitor = new AliasTableReferenceVisitor(targetIdentifier);

            fromClause.Accept(visitor);

            return visitor.MatchedTable;
        }
        /// <summary>
        /// Resolves the actual table reference used as the UPDATE target.
        /// </summary>
        /// <param name="node">The UPDATE statement.</param>
        /// <returns>
        /// The matching table reference, or null if the target cannot be resolved.
        /// </returns>
        //private NamedTableReference? ResolveUpdateTarget(UpdateStatement node)
        //{
        //    var target = node.UpdateSpecification?.Target;

        //    if (target is not NamedTableReference targetTable)
        //        return null;

        //    // Direct temporary table target.
        //    var directName = GetTemporaryTableName(targetTable.SchemaObject);

        //    if (directName != null)
        //        return targetTable;

        //    // In UPDATE alias syntax, the target identifier is stored
        //    // in SchemaObject rather than the Alias property.
        //    var targetIdentifier = targetTable.SchemaObject?.BaseIdentifier?.Value;

        //    if (string.IsNullOrWhiteSpace(targetIdentifier))
        //        return null;

        //    var fromClause = node.UpdateSpecification?.FromClause;

        //    if (fromClause == null)
        //        return null;

        //    var visitor = new AliasTableReferenceVisitor(targetIdentifier);

        //    fromClause.Accept(visitor);

        //    return visitor.MatchedTable;
        //}
        /// <summary>
        /// Finds a named table reference matching a specified alias.
        /// </summary>
        private sealed class AliasTableReferenceVisitor : TSqlFragmentVisitor
        {
            private readonly string _alias;

            public NamedTableReference? MatchedTable { get; private set; }

            public AliasTableReferenceVisitor(string alias)
            {
                _alias = alias;
            }

            public override void ExplicitVisit(NamedTableReference node)
            {
                if (MatchedTable == null &&
                    string.Equals(
                        node.Alias?.Value,
                        _alias,
                        StringComparison.OrdinalIgnoreCase))
                {
                    MatchedTable = node;
                }

                base.ExplicitVisit(node);
            }
        }
        /// <summary>
        /// Processes references to temporary tables.
        /// </summary>
        /// <param name="node">The named table reference.</param>
        public override void ExplicitVisit(NamedTableReference node)
        {
            var name = GetTemporaryTableName(node.SchemaObject);

            if (name != null)
            {
                var table = GetOrCreate(name);
                if (!_registeredReferenceOffsets.Add(node.StartOffset))
                {
                    base.ExplicitVisit(node);
                    return;
                }
                table.ReferenceCount++;

                AddEvent(
     name,
     SqlTemporaryTableEventType.Reference,
     node,
     operationType: _currentOperation);
            }

            base.ExplicitVisit(node);
        }
        private SqlTemporaryTableOperationType _currentOperation =
    SqlTemporaryTableOperationType.Unknown;
        private readonly HashSet<int> _registeredReferenceOffsets = new();
        /// <summary>
        /// Gets or creates the state associated with a temporary table.
        /// </summary>
        internal TemporaryTableState GetOrCreate(string name)
        {
            if (!Tables.TryGetValue(name, out var state))
            {
                state = new TemporaryTableState();
                Tables.Add(name, state);
            }

            return state;
        }

        /// <summary>
        /// Extracts a temporary table name from a schema object.
        /// </summary>
        private static string? GetTemporaryTableName(
            SchemaObjectName? schemaObject)
        {
            if (schemaObject?.Identifiers.Count != 1)
                return null;

            var name = schemaObject.Identifiers[0].Value;

            return name.StartsWith("#", StringComparison.Ordinal)
                ? name
                : null;
        }

        /// <summary>
        /// Stores mutable information during AST traversal.
        /// </summary>
        internal sealed class TemporaryTableState
        {
            public int ReferenceCount { get; set; }

            public bool IsCreated { get; set; }

            public bool IsDropped { get; set; }
        }


    }
}

```

## File: `Analysis/TemporaryTables/SqlTemporaryTableLifecycleAnalyzer.cs`

### Types

- `class` `SqlTemporaryTableLifecycleAnalyzer`

### Source code

```cs
using GenerateDynamicSql.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Analysis.TemporaryTables
{
    /// <summary>
    /// Analyzes temporary table lifecycle events and detects invalid usage order.
    /// </summary>
    public sealed class SqlTemporaryTableLifecycleAnalyzer
    {
        /// <summary>
        /// Analyzes temporary table lifecycle events.
        /// </summary>
        /// <param name="events">The lifecycle events ordered by SQL offset.</param>
        /// <returns>The lifecycle analysis result.</returns>
        public SqlTemporaryTableLifecycleResult Analyze(
            IReadOnlyList<SqlTemporaryTableEvent> events)
        {
            ArgumentNullException.ThrowIfNull(events);

            var issues = new List<SqlTemporaryTableLifecycleIssue>();

            var states = new Dictionary<string, bool>(
                StringComparer.OrdinalIgnoreCase);

            foreach (var item in events.OrderBy(x => x.StartOffset))
            {
                states.TryGetValue(item.TableName, out var isCreated);

                switch (item.EventType)
                {
                    case SqlTemporaryTableEventType.Create:
                    case SqlTemporaryTableEventType.SelectInto:

                        if (isCreated)
                        {
                            issues.Add(new SqlTemporaryTableLifecycleIssue
                            {
                                TableName = item.TableName,
                                IssueType = SqlTemporaryTableLifecycleIssueType.DuplicateCreate,
                                StartOffset = item.StartOffset,
                                Message = $"Temporary table '{item.TableName}' is created more than once without being dropped."
                            });
                        }
                        else
                        {
                            states[item.TableName] = true;
                        }

                        break;

                    case SqlTemporaryTableEventType.Reference:

                        if (!isCreated)
                        {
                            var wasDropped = events.Any(x =>
                                string.Equals(
                                    x.TableName,
                                    item.TableName,
                                    StringComparison.OrdinalIgnoreCase) &&
                                x.EventType == SqlTemporaryTableEventType.Drop &&
                                x.StartOffset < item.StartOffset);

                            issues.Add(new SqlTemporaryTableLifecycleIssue
                            {
                                TableName = item.TableName,
                                IssueType = wasDropped
                                    ? SqlTemporaryTableLifecycleIssueType.ReferenceAfterDrop
                                    : SqlTemporaryTableLifecycleIssueType.ReferenceBeforeCreate,

                                StartOffset = item.StartOffset,

                                Message = wasDropped
                                    ? $"Temporary table '{item.TableName}' is referenced after being dropped."
                                    : $"Temporary table '{item.TableName}' is referenced before being created."
                            });
                        }

                        break;

                    case SqlTemporaryTableEventType.Drop:

                        if (isCreated)
                        {
                            states[item.TableName] = false;
                        }
                        else if (!item.IsIfExists)
                        {
                            issues.Add(new SqlTemporaryTableLifecycleIssue
                            {
                                TableName = item.TableName,
                                IssueType = SqlTemporaryTableLifecycleIssueType.DropBeforeCreate,
                                StartOffset = item.StartOffset,
                                Message = $"Temporary table '{item.TableName}' is dropped before being created."
                            });
                        }

                        break;
                }
            }

            return new SqlTemporaryTableLifecycleResult
            {
                Issues = issues
            };
        }
    }
}

```
