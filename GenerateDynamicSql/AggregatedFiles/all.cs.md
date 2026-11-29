# Combined Files: `.cs`

Each section identifies the original file, followed by its content in a separate code block.

## File: `Analysis/TemporaryTables/SqlTemporaryTableAnalyzer.cs`

### Description
Original file content is shown in the code block below.

### Content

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

### Description
Original file content is shown in the code block below.

### Content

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

## File: `Analysis/SqlTextHelper.cs`

### Description
Original file content is shown in the code block below.

### Content

```cs
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Analysis
    {
    internal class SqlTextHelper
        {
        }
    }

```

## File: `Generation/DynamicSqlBuilder.cs`

### Description
Original file content is shown in the code block below.

### Content

```cs
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Generation
    {
    public sealed class DynamicSqlBuilder
        {
        //public string ConvertScript(string script)
        //    {

        //    //var regex = @"(?<=^ ([^'""] |['][^']*['] |[""][^""]*[""])*) (--.*$|/\*(.|\n)*?\*/)";
        //    //script = Regex.Replace(script, regex, "$1");

        //    var index = script.IndexOf("DECLARE") + 7;
        //    var tmpScript = script.Substring(index).Trim();
        //    var str = tmpScript[0];
        //    var str2 = tmpScript[10];
        //    var str3 = tmpScript[5];
        //    var parameters = new Dictionary<string, string>();
        //    while (true)
        //        {
        //        if (!tmpScript.StartsWith("@"))
        //            break;

        //        var parantesisCount = 0;
        //        for (int i = 0; ; i++)
        //            {
        //            if (tmpScript[i] == '(')
        //                parantesisCount++;
        //            if (tmpScript[i] == ')')
        //                parantesisCount--;
        //            if ((tmpScript[i] == ',' || tmpScript[i] == '\r') && parantesisCount == 0)
        //                {
        //                index = i;
        //                break;
        //                }
        //            }

        //        var parameterLine = tmpScript.Substring(0, index);
        //        parameterLine = parameterLine.Replace("  ", " ").Replace("   ", " ").Replace("    ", " ").Replace("     ", " ").Replace("      ", " ").Replace("       ", " ").Replace("        ", " ");
        //        parameterLine = parameterLine.Split('=').FirstOrDefault();
        //        var parameterSections = parameterLine.Split(' ');
        //        parameters.Add(parameterSections[0], parameterSections[1]);

        //        tmpScript = tmpScript.Substring(index + 1).Trim();
        //        }

        //    index = script.ToLower().LastIndexOf(";with");
        //    if (index == -1)
        //        index = script.ToLower().LastIndexOf("select");
        //    var beforeSelectScript = script.Substring(0, index);
        //    var selectScript = script.Substring(index);

        //    var offsetIndex = selectScript.ToLower().LastIndexOf("offset");
        //    if (offsetIndex == -1)
        //        {
        //        offsetIndex = selectScript.Length;
        //        }

        //    var lastOrderByIndex = selectScript.Substring(0, offsetIndex).ToLower().LastIndexOf("order by");
        //    var beforeOrderByScript = selectScript.Substring(0, lastOrderByIndex);
        //    var DefaultOrderByScript = selectScript.Substring(lastOrderByIndex, offsetIndex - lastOrderByIndex);
        //    var lastByIndex = DefaultOrderByScript.ToLower().LastIndexOf("by");
        //    var DefaultByScript = DefaultOrderByScript.Substring(0, lastByIndex + 2).ToLower();
        //    DefaultOrderByScript = DefaultOrderByScript.ToLower().Replace(DefaultByScript, " ");
        //    DefaultOrderByScript = DefaultOrderByScript.Replace("\r", "").Replace("\n", "").Replace("\t", "");

        //    var afterOrderByScript = "";
        //    offsetIndex = selectScript.ToLower().LastIndexOf("ROWS FETCH NEXT @PageSize ROWS ONLY".ToLower());

        //    if (offsetIndex != -1)
        //        {
        //        offsetIndex += ("ROWS FETCH NEXT @PageSize ROWS ONLY".Length);
        //        afterOrderByScript = selectScript.Substring(offsetIndex);
        //        afterOrderByScript = afterOrderByScript.Trim();

        //        if (afterOrderByScript.ToLower().EndsWith("end"))
        //            afterOrderByScript = afterOrderByScript.Substring(0, afterOrderByScript.ToLower().LastIndexOf("end")).Trim();
        //        }
        //    string DefualtOrder = "IF @SortExp IS NULL " + "\n" + "Set @SortExp=" + "'" + DefaultOrderByScript + "'" + "\n";
        //    beforeSelectScript += DefualtOrder;
        //    var newScript = new StringBuilder();
        //    newScript.Append(beforeSelectScript);
        //    newScript.AppendLine("DECLARE @Sql NVARCHAR(MAX) = N'");
        //    newScript.Append("\t").Append(beforeOrderByScript.Replace("'", "''"));
        //    newScript.Append("ORDER BY '");
        //    newScript.AppendLine(" + @SortExp + ' '");
        //    if (parameters.Any(x => x.Key.ToLower().Contains("pageindex")))
        //        newScript.Append("\t").AppendLine("+ 'OFFSET ((@PageIndex - 1) * @PageSize) ROWS FETCH NEXT @PageSize ROWS ONLY ");
        //    newScript.AppendLine();

        //    newScript.Append("\t").AppendLine(afterOrderByScript.Replace("'", "''"));
        //    newScript.Append("\t").AppendLine("'");

        //    newScript.Append("\t").AppendLine("set @Sql = @Sql + CONVERT(NVARCHAR(MAX),REPLICATE(' ', 8000))").AppendLine();

        //    newScript.Append("\t").AppendLine("EXECUTE sp_executesql @Sql,");
        //    newScript.Append("\t\t").Append("N'");
        //    foreach (var parameter in parameters)
        //        {
        //        var seperator = parameter.Key == parameters.Last().Key ? "" : ",";

        //        if (seperator == ",")
        //            newScript.Append("\t\t").AppendLine(parameter.Key + " " + parameter.Value + seperator);
        //        else
        //            newScript.Append("\t\t").Append(parameter.Key + " " + parameter.Value + seperator);
        //        }
        //    newScript.AppendLine("',");
        //    foreach (var parameter in parameters)
        //        {
        //        var seperator = parameter.Key == parameters.Last().Key ? "" : ",";

        //        if (seperator == ",")
        //            newScript.Append("\t\t").AppendLine(parameter.Key + " = " + parameter.Key + (parameter.Key == parameters.Last().Key ? "" : ","));
        //        else
        //            newScript.Append("\t\t").Append(parameter.Key + " = " + parameter.Key + (parameter.Key == parameters.Last().Key ? "" : ","));
        //        }
        //    newScript.Append(";");
        //    newScript.AppendLine().Append("End");

        //    return newScript.ToString();
        //    }

        //public static void ConvertScripts(string sourcePath, string destinationPath)
        //    {
        //    try
        //        {
        //        List<string> ErrorList;
        //        if (!sourcePath.Contains(@":"))
        //            sourcePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, sourcePath);

        //        var sourceFolderName = new DirectoryInfo(sourcePath).Name;

        //        if (!destinationPath.Contains(@":"))
        //            destinationPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, destinationPath);

        //        if (!Directory.Exists(destinationPath))
        //            Directory.CreateDirectory(destinationPath);

        //        destinationPath = Path.Combine(destinationPath, sourceFolderName);

        //        if (Directory.Exists(destinationPath))
        //            Directory.Delete(destinationPath, true);

        //        Directory.CreateDirectory(destinationPath);

        //        // delete all files in destination folder
        //        System.IO.DirectoryInfo di = new DirectoryInfo(destinationPath);

        //        // create folders on destination path
        //        foreach (string dirPath in Directory.GetDirectories(sourcePath, "*", SearchOption.TopDirectoryOnly))
        //            {
        //            Directory.CreateDirectory(dirPath.Replace(sourcePath, destinationPath));
        //            foreach (string SubdirPath in Directory.GetDirectories(dirPath, "*", SearchOption.TopDirectoryOnly))
        //                {
        //                var SubdirPathdi = new DirectoryInfo(SubdirPath);
        //                Directory.CreateDirectory(SubdirPath.Replace(dirPath, destinationPath + @"\" + SubdirPathdi.Parent));

        //                foreach (string SubSubdirPath in Directory.GetDirectories(SubdirPath, "*", SearchOption.TopDirectoryOnly))
        //                    {
        //                    var SubSubdirPathdi = new DirectoryInfo(SubSubdirPath);
        //                    Directory.CreateDirectory(SubSubdirPath.Replace(SubdirPath, destinationPath + @"\" + SubdirPathdi.Parent + @"\" + SubSubdirPathdi.Parent));

        //                    }
        //                }
        //            }

        //        var SubFolder = Directory.GetDirectories(sourcePath, "*", SearchOption.TopDirectoryOnly);
        //        #region HeadFolder
        //        di = new DirectoryInfo(sourcePath);
        //        FileInfo[] fileInfos = di.GetFiles("*.sql", SearchOption.TopDirectoryOnly);
        //        foreach (var fileInfo in fileInfos)
        //            {
        //            string script = fileInfo.OpenText().ReadToEnd();

        //            try
        //                {
        //                var destinationFilePath = Path.Combine(destinationPath, fileInfo.Name);
        //                if (!script.Contains("@SortExp"))
        //                    System.IO.File.WriteAllText(destinationFilePath, script);
        //                else
        //                    {
        //                    string OrginScripts = script;
        //                    script = RemoveComments(script, true);
        //                    if (string.IsNullOrWhiteSpace(script))
        //                        System.IO.File.WriteAllText(destinationFilePath, OrginScripts);
        //                    else
        //                        {
        //                        if (HaveLimitRow(script))
        //                            {
        //                            var FinalScript = ConvertScript(script, destinationFilePath);
        //                            if (IsSQLQueryValid(FinalScript, out ErrorList))
        //                                System.IO.File.WriteAllText(destinationFilePath, FinalScript);
        //                            else
        //                                //throw new Exception("FileName:"+fileInfo.Name+"Error:"+ErrorList?.FirstOrDefault());
        //                                throw new Exception(ErrorList?.FirstOrDefault());
        //                            }

        //                        else
        //                            System.IO.File.WriteAllText(destinationFilePath, OrginScripts);
        //                        }
        //                    }


        //                Console.ForegroundColor = ConsoleColor.White;
        //                Console.WriteLine($"done: {fileInfo.Name}");
        //                }
        //            catch (Exception ex)
        //                {
        //                Console.ForegroundColor = ConsoleColor.Red;
        //                Console.WriteLine($"error converting script: {fileInfo.Name} ({fileInfo.DirectoryName})" + "\n" + "Error:" + ex.Message);
        //                }
        //            }
        //        #endregion
        //        #region FolderLayer2
        //        foreach (var SubFolderPath in SubFolder)
        //            {

        //            var SubFolderdi = new DirectoryInfo(SubFolderPath);
        //            FileInfo[] SubFolderfileInfos = SubFolderdi.GetFiles("*.sql", SearchOption.TopDirectoryOnly);

        //            string destinationSubFolderPath = destinationPath + @"\" + SubFolderdi.Name;
        //            foreach (var fileInfo in SubFolderfileInfos)
        //                {
        //                string script = fileInfo.OpenText().ReadToEnd();

        //                try
        //                    {
        //                    var destinationFilePath = Path.Combine(destinationSubFolderPath, fileInfo.Name);
        //                    if (!script.Contains("@SortExp"))
        //                        System.IO.File.WriteAllText(destinationFilePath, script);
        //                    else
        //                        {
        //                        string OrginScripts = script;
        //                        script = RemoveComments(script, true);
        //                        if (string.IsNullOrWhiteSpace(script))
        //                            System.IO.File.WriteAllText(destinationFilePath, OrginScripts);
        //                        else
        //                            {
        //                            if (HaveLimitRow(script))
        //                                {
        //                                var FinalScript = ConvertScript(script, destinationFilePath);
        //                                if (IsSQLQueryValid(FinalScript, out ErrorList))
        //                                    System.IO.File.WriteAllText(destinationFilePath, FinalScript);
        //                                else
        //                                    //throw new Exception("FileName:"+fileInfo.Name+"Error:"+ErrorList?.FirstOrDefault());
        //                                    throw new Exception(ErrorList?.FirstOrDefault());
        //                                }

        //                            else
        //                                System.IO.File.WriteAllText(destinationFilePath, OrginScripts);
        //                            }

        //                        }

        //                    Console.ForegroundColor = ConsoleColor.White;
        //                    Console.WriteLine($"done: {fileInfo.Name}");
        //                    }
        //                catch (Exception ex)
        //                    {
        //                    Console.ForegroundColor = ConsoleColor.Red;
        //                    Console.WriteLine($"error converting script: {fileInfo.Name} ({fileInfo.DirectoryName})" + "\n" + "Error:" + ex.Message);
        //                    }
        //                }

        //            var SubSubFolder = Directory.GetDirectories(SubFolderPath, "*", SearchOption.TopDirectoryOnly);
        //            if (SubSubFolder.Length > 0)
        //                GenerateScript(destinationPath, SubFolderdi, SubSubFolder);

        //            }
        //        #endregion

        //        Console.WriteLine($"converting scripts finished ...");
        //        Console.WriteLine();
        //        Console.WriteLine();
        //        Console.WriteLine();
        //        }
        //    catch (Exception ex)
        //        {
        //        Console.Write(ex);
        //        }
        //    }
        //public static string RemoveComments(string input, bool preservePositions, bool removeLiterals = false)
        //    {
        //    //based on http://stackoverflow.com/questions/3524317/regex-to-strip-line-comments-from-c-sharp/3524689#3524689
        //    var lineComments = @"--(.*?)\r?\n";
        //    var lineCommentsOnLastLine = @"--(.*?)$"; // because it's possible that there's no \r\n after the last line comment
        //                                              // literals ('literals'), bracketedIdentifiers ([object]) and quotedIdentifiers ("object"), they follow the same structure:
        //                                              // there's the start character, any consecutive pairs of closing characters are considered part of the literal/identifier, and then comes the closing character
        //    var literals = @"('(('')|[^'])*')"; // 'John', 'O''malley''s', etc
        //    var bracketedIdentifiers = @"\[((\]\])|[^\]])* \]"; // [object], [ % object]] ], etc
        //    var quotedIdentifiers = @"(\""((\""\"")|[^""])*\"")"; // "object", "object[]", etc - when QUOTED_IDENTIFIER is set to ON, they are identifiers, else they are literals
        //                                                          //var blockComments = @"/\*(.*?)\*/";  //the original code was for C#, but Microsoft SQL allows a nested block comments // //https://msdn.microsoft.com/en-us/library/ms178623.aspx

        //    //so we should use balancing groups // http://weblogs.asp.net/whaggard/377025
        //    var nestedBlockComments = @"/\*
        //                         (?>
        //                         /\*  (?<LEVEL>)      # On opening push level
        //                         | 
        //                         \*/ (?<-LEVEL>)     # On closing pop level
        //                         |
        //                         (?! /\* | \*/ ) . # Match any char unless the opening and closing strings   
        //                         )+                         # /* or */ in the lookahead string
        //                         (?(LEVEL)(?!))             # If level exists then fail
        //                         \*/";

        //    string noComments = Regex.Replace(input,
        //        nestedBlockComments + "|" + lineComments + "|" + lineCommentsOnLastLine + "|" + literals + "|" + bracketedIdentifiers + "|" + quotedIdentifiers,
        //        me =>
        //        {
        //            if (me.Value.StartsWith("/*") && preservePositions)
        //                return everythingExceptNewLines.Replace(me.Value, " "); // preserve positions and keep line-breaks // return new string(' ', me.Value.Length);
        //            else if (me.Value.StartsWith("/*") && !preservePositions)
        //                return "";
        //            else if (me.Value.StartsWith("--") && preservePositions)
        //                return everythingExceptNewLines.Replace(me.Value, " "); // preserve positions and keep line-breaks
        //            else if (me.Value.StartsWith("--") && !preservePositions)
        //                return everythingExceptNewLines.Replace(me.Value, ""); // preserve only line-breaks // Environment.NewLine;
        //            else if (me.Value.StartsWith("[") || me.Value.StartsWith("\""))
        //                return me.Value; // do not remove object identifiers ever
        //            else if (!removeLiterals) // Keep the literal strings
        //                return me.Value;
        //            else if (removeLiterals && preservePositions) // remove literals, but preserving positions and line-breaks
        //                {
        //                var literalWithLineBreaks = everythingExceptNewLines.Replace(me.Value, " ");
        //                return "'" + literalWithLineBreaks.Substring(1, literalWithLineBreaks.Length - 2) + "'";
        //                }
        //            else if (removeLiterals && !preservePositions) // wrap completely all literals
        //                return "''";
        //            else
        //                throw new NotImplementedException();
        //        },
        //        RegexOptions.Singleline | RegexOptions.IgnorePatternWhitespace);
        //    return noComments;
        //    }
        //private static bool HaveLimitRow(string script)
        //    {
        //    var offsetIndex = script.ToLower().LastIndexOf("offset");
        //    var fetchIndex = script.ToLower().LastIndexOf("fetch");
        //    if (fetchIndex != -1 && offsetIndex != -1)
        //        return true;
        //    else
        //        return false;

        //    }
        }
    }

```

## File: `Generation/DynamicSqlGenerator.cs`

### Description
Original file content is shown in the code block below.

### Content

```cs
using GenerateDynamicSql.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Generation;

public sealed class DynamicSqlGenerator
{
    public DynamicSqlResult Generate(
        string sqlBody,
        IReadOnlyList<SqlParameterDefinition> parameters)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sqlBody);
        ArgumentNullException.ThrowIfNull(parameters);

        var parameterDefinitions = BuildParameterDefinitions(parameters);
        var parameterBindings = BuildParameterBindings(parameters);

        var sql = new StringBuilder();

        sql.AppendLine("DECLARE @SQL NVARCHAR(MAX);");
        sql.AppendLine();

        sql.AppendLine("SET @SQL = N'");
        sql.AppendLine(EscapeSqlString(sqlBody));
        sql.AppendLine("';");
        sql.AppendLine();

        sql.AppendLine("EXEC sys.sp_executesql");
        sql.AppendLine("    @SQL,");

        if (parameters.Count > 0)
        {
            sql.AppendLine($"    N'{EscapeSqlString(parameterDefinitions)}',");

            sql.AppendLine($"    {parameterBindings};");
        }
        else
        {
            sql.AppendLine("    NULL;");
        }

        return new DynamicSqlResult
        {
            Sql = sql.ToString(),
            ParameterDefinitions = parameterDefinitions,
            Parameters = parameters
        };
    }

    private static string BuildParameterDefinitions(
        IReadOnlyList<SqlParameterDefinition> parameters)
    {
        return string.Join(
            ", ",
            parameters.Select(p => $"{p.Name} {p.DataType}"));
    }

    private static string BuildParameterBindings(
        IReadOnlyList<SqlParameterDefinition> parameters)
    {
        return string.Join(
            ", ",
            parameters.Select(p => $"{p.Name} = {p.Name}"));
    }

    private static string EscapeSqlString(string value)
    {
        return value.Replace("'", "''");
    }
}
```

## File: `Generation/StoredProcedureDynamicSqlGenerator.cs`

### Description
Original file content is shown in the code block below.

### Content

```cs
using GenerateDynamicSql.Models;
using GenerateDynamicSql.Parsing;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Generation
{

    using System.Text;

    public sealed class StoredProcedureDynamicSqlGenerator
    {
        public string Generate(SqlParseResult parseResult)
        {
            ArgumentNullException.ThrowIfNull(parseResult);

            if (!parseResult.IsValid)
                throw new InvalidOperationException("SQL is not valid.");

            if (parseResult.InputType != SqlInputType.StoredProcedure)
                throw new InvalidOperationException(
                    "Input must be a stored procedure.");

            if (parseResult.ParameterResolution is { IsValid: false } resolution)
            {
                throw new InvalidOperationException(
                    string.Join("; ", resolution.Errors));
            }

            var parameters = parseResult.Parameters;

            var originalScript = parseResult.OriginalScript;
            var bodyStart = parseResult.SqlBodyStartOffset;
            var bodyLength = parseResult.SqlBodyLength;

            if (bodyStart < 0 || bodyLength <= 0 ||
                bodyStart > originalScript.Length ||
                bodyLength > originalScript.Length - bodyStart)
            {
                throw new InvalidOperationException(
                    "Invalid SQL body range.");
            }

            var header = originalScript[..bodyStart];
            var suffix = originalScript[(bodyStart + bodyLength)..];

            var returnDetector = new SqlReturnStatementDetector();

            var hasReturn = returnDetector.ContainsReturn(
                parseResult.SqlBody);

            var returnVariable = hasReturn
                ? GenerateUniqueVariableName(parseResult)
                : null;

            var sqlBody = hasReturn
                ? new SqlReturnStatementRewriter().Rewrite(
                    parseResult.SqlBody,
                    returnVariable!)
                : parseResult.SqlBody;

            var parameterDefinitions = BuildParameterDefinitions(parameters);
            var parameterBindings = BuildParameterBindings(parameters);

            if (hasReturn)
            {
                parameterDefinitions = AppendParameter(
                    parameterDefinitions,
                    $"{returnVariable} INT OUTPUT");

                parameterBindings = AppendParameter(
                    parameterBindings,
                    $"{returnVariable} = {returnVariable} OUTPUT");
            }

            var sql = new StringBuilder();

            if (hasReturn)
            {
                sql.AppendLine(
                    $"DECLARE {returnVariable} INT = 0;");
            }

            sql.AppendLine("DECLARE @SQL NVARCHAR(MAX);");
            sql.AppendLine();

            sql.AppendLine("SET @SQL = N'");
            sql.AppendLine(EscapeSqlString(sqlBody));
            sql.AppendLine("';");
            sql.AppendLine();

            sql.AppendLine("EXEC sys.sp_executesql");
            sql.AppendLine("    @SQL");

            if (!string.IsNullOrEmpty(parameterDefinitions))
            {
                sql.AppendLine(
                    "    , N'" +
                    EscapeSqlString(parameterDefinitions) + "'");

                sql.AppendLine(
                    "    , " + parameterBindings + ";");
            }
            else
            {
                sql.AppendLine(";");
            }

            if (hasReturn)
            {
                sql.AppendLine();
                sql.AppendLine($"RETURN {returnVariable};");
            }

            return header + sql + suffix;
        }

        private static string BuildParameterDefinitions(
            IReadOnlyList<SqlParameterDefinition> parameters)
        {
            return string.Join(
                ", ",
                parameters.Select(p =>
                    $"{p.Name} {p.DataType}" +
                    (p.IsOutput ? " OUTPUT" : "")));
        }

        private static string BuildParameterBindings(
            IReadOnlyList<SqlParameterDefinition> parameters)
        {
            return string.Join(
                ", ",
                parameters.Select(p =>
                    $"{p.Name} = {p.Name}" +
                    (p.IsOutput ? " OUTPUT" : "")));
        }

        private static string AppendParameter(
            string existing,
            string parameter)
        {
            return string.IsNullOrEmpty(existing)
                ? parameter
                : existing + ", " + parameter;
        }

        private static string GenerateUniqueVariableName(
            SqlParseResult parseResult)
        {
            var usedNames = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);

            foreach (var parameter in parseResult.Parameters)
                usedNames.Add(parameter.Name);

            foreach (var parameter in parseResult.AdditionalParameters)
                usedNames.Add(parameter.Name);

            foreach (var variable in parseResult.VariableDiscovery.LocalVariables)
                usedNames.Add(variable.Name);

            foreach (var variable in parseResult.VariableDiscovery.ReferencedVariables)
                usedNames.Add(variable);

            const string baseName = "@__GeneratedReturnValue";

            var candidate = baseName;
            var index = 1;

            while (usedNames.Contains(candidate))
            {
                candidate = $"{baseName}{index}";
                index++;
            }

            return candidate;
        }

        private static string EscapeSqlString(string value)
        {
            return value.Replace("'", "''");
        }
    }

    public sealed class StoredProcedureDynamicSqlGeneratorOld
    {
        public string Generate(SqlParseResult parseResult)
        {
            ArgumentNullException.ThrowIfNull(parseResult);

            if (!parseResult.IsValid)
                throw new InvalidOperationException("SQL is not valid.");
            var returnDetector = new SqlReturnStatementDetector();

            if (returnDetector.ContainsReturn(parseResult.SqlBody))
            {
                throw new NotSupportedException(
                    "Stored procedures containing RETURN statements " +
                    "are not supported yet.");
            }
            // var parameters = parseResult.ParameterResolution.Parameters;
            var parameters = parseResult.Parameters;
            var originalScript = parseResult.OriginalScript;
            var bodyStart = parseResult.SqlBodyStartOffset;
            var bodyLength = parseResult.SqlBodyLength;

            var header = originalScript[..bodyStart];

            var suffix = originalScript[(bodyStart + bodyLength)..];

            var parameterDefinitions = BuildParameterDefinitions(parameters);
            var parameterBindings = BuildParameterBindings(parameters);
            if (!parseResult.ParameterResolution.IsValid)
            {
                throw new InvalidOperationException(
                    string.Join("; ", parseResult.ParameterResolution.Errors));
            }
            var sql = new StringBuilder();

            sql.AppendLine();
            sql.AppendLine("DECLARE @_GeneratedDynamicSql NVARCHAR(MAX);");
            sql.AppendLine();

            sql.AppendLine("SET @_GeneratedDynamicSql = N'");
            sql.AppendLine(EscapeSqlString(parseResult.SqlBody));
            sql.AppendLine("';");
            sql.AppendLine();

            sql.AppendLine("EXEC sys.sp_executesql");
            sql.AppendLine("    @_GeneratedDynamicSql");

            if (parameters.Count > 0)
            {
                sql.AppendLine("    , N'" + EscapeSqlString(parameterDefinitions) + "'");
                sql.AppendLine("    , " + parameterBindings + ";");
            }
            else
            {
                sql.AppendLine(";");
            }

            return header + sql + suffix;
        }

        private static string BuildParameterDefinitions(
            IReadOnlyList<SqlParameterDefinition> parameters)
        {
            return string.Join(
                ", ",
                parameters.Select(p =>
                    $"{p.Name} {p.DataType}" +
                    (p.IsOutput ? " OUTPUT" : "")));
        }

        private static string BuildParameterBindings(
            IReadOnlyList<SqlParameterDefinition> parameters)
        {
            return string.Join(
                ", ",
                parameters.Select(p =>
                    $"{p.Name} = {p.Name}" +
                    (p.IsOutput ? " OUTPUT" : "")));
        }

        private static string EscapeSqlString(string value)
        {
            return value.Replace("'", "''");
        }
    }
}

```

## File: `Models/DynamicSqlResult.cs`

### Description
Original file content is shown in the code block below.

### Content

```cs
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models;

public sealed class DynamicSqlResult
{
    public required string Sql { get; init; }

    public required string ParameterDefinitions { get; init; }

    public IReadOnlyList<SqlParameterDefinition> Parameters { get; init; }
        = Array.Empty<SqlParameterDefinition>();
}
```

## File: `Models/SqlBodyExtractionResult.cs`

### Description
Original file content is shown in the code block below.

### Content

```cs
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models
{
    public sealed class SqlBodyExtractionResult
    {
        public required string SqlBody { get; init; }
        public required int StartOffset { get; init; }
        public required int Length { get; init; }
    }
}

```

## File: `Models/SqlInput.cs`

### Description
Original file content is shown in the code block below.

### Content

```cs
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models;
    public sealed class SqlInput
    {
        public required string Script { get; init; }

        public SqlInputType InputType { get; init; } = SqlInputType.Auto;

        public string? AdditionalParameterDefinitions { get; init; }
    }
    public enum SqlInputType
    {
        Auto,
        Query,
        StoredProcedure
    } 
```

## File: `Models/SqlLocalVariable.cs`

### Description
Original file content is shown in the code block below.

### Content

```cs
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models;

public sealed class SqlLocalVariable
{
    public required string Name { get; init; }

    public required string DataType { get; init; }
}

```

## File: `Models/SqlParameterDefinition.cs`

### Description
Original file content is shown in the code block below.

### Content

```cs
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models;

public sealed class SqlParameterDefinition
{
    public required string Name { get; init; }

    public required string DataType { get; init; }

    public string? DefaultValue { get; init; }

    public bool IsOutput { get; init; }
}

```

## File: `Models/SqlParameterResolutionResult.cs`

### Description
Original file content is shown in the code block below.

### Content

```cs
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models;

public sealed class SqlParameterResolutionResult
{
    public IReadOnlyList<SqlParameterDefinition> Parameters { get; init; }
        = Array.Empty<SqlParameterDefinition>();

    public IReadOnlyList<string> Errors { get; init; }
        = Array.Empty<string>();

    public bool IsValid => Errors.Count == 0;
}
```

## File: `Models/SqlParseResult.cs`

### Description
Original file content is shown in the code block below.

### Content

```cs
using GenerateDynamicSql.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models;
public sealed class SqlParseResult
{
    public required SqlInputType InputType { get; init; }

    public required string OriginalScript { get; init; }

    public required string SqlBody { get; init; }

    public bool IsValid { get; init; }

    public IReadOnlyList<string> Errors { get; init; }
        = Array.Empty<string>();
    public IReadOnlyList<SqlParameterDefinition> Parameters { get; init; }
    = Array.Empty<SqlParameterDefinition>();
    public SqlVariableDiscoveryResult? VariableDiscovery { get; init; }
    public IReadOnlyList<SqlParameterDefinition> AdditionalParameters { get; init; }
    = Array.Empty<SqlParameterDefinition>();
    public SqlParameterResolutionResult? ParameterResolution { get; init; }
 
    public int SqlBodyStartOffset { get; init; }

    public int SqlBodyLength { get; init; }
}
```

## File: `Models/SqlTemporaryTableAnalysisResult.cs`

### Description
Original file content is shown in the code block below.

### Content

```cs
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models;
/// <summary>
/// Contains the results of temporary table analysis.
/// </summary>
public sealed class SqlTemporaryTableAnalysisResult
{
    /// <summary>
    /// Gets the discovered temporary tables.
    /// </summary>
    public IReadOnlyList<SqlTemporaryTableInfo> Tables { get; init; }
        = Array.Empty<SqlTemporaryTableInfo>();

    /// <summary>
    /// Gets the analysis errors.
    /// </summary>
    public IReadOnlyList<string> Errors { get; init; }
        = Array.Empty<string>();

    /// <summary>
    /// Gets a value indicating whether the analysis completed successfully.
    /// </summary>
    public bool IsValid => Errors.Count == 0;

    /// <summary>
    /// Gets a value indicating whether any temporary table was discovered.
    /// </summary>
    public bool HasTemporaryTables => Tables.Count > 0;
    /// <summary>
    /// Gets the lifecycle events discovered in the SQL script.
    /// </summary>
    public IReadOnlyList<SqlTemporaryTableEvent> Events { get; init; }
        = Array.Empty<SqlTemporaryTableEvent>();
}

```

## File: `Models/SqlTemporaryTableEvent.cs`

### Description
Original file content is shown in the code block below.

### Content

```cs
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models
{
    /// <summary>
    /// Defines the types of temporary table lifecycle events.
    /// </summary>
    public enum SqlTemporaryTableEventType
    {
        Create,
        SelectInto,
        Reference,
        Drop
    }
    /// <summary>
    /// Defines the types of operations performed on temporary tables.
    /// </summary>
    public enum SqlTemporaryTableOperationType
    {
        Unknown,
        Select,
        Insert,
        Update,
        Delete,
        Merge
    }

    /// <summary>
    /// Represents a lifecycle event associated with a temporary table.
    /// </summary>
    public sealed class SqlTemporaryTableEvent
    {
        /// <summary>
        /// Gets the temporary table name.
        /// </summary>
        public required string TableName { get; init; }

        /// <summary>
        /// Gets the event type.
        /// </summary>
        public required SqlTemporaryTableEventType EventType { get; init; }

        /// <summary>
        /// Gets the starting offset of the event in the original SQL script.
        /// </summary>
        public int StartOffset { get; init; }

        /// <summary>
        /// Gets the length of the SQL fragment associated with the event.
        /// </summary>
        public int FragmentLength { get; init; }
        /// <summary>
        /// Gets a value indicating whether the DROP statement uses IF EXISTS.
        /// </summary>
        public bool IsIfExists { get; init; }
        /// <summary>
        /// Gets the SQL operation associated with this event.
        /// </summary>
        public SqlTemporaryTableOperationType OperationType { get; init; }
            = SqlTemporaryTableOperationType.Unknown;
    }
}

```

## File: `Models/SqlTemporaryTableInfo.cs`

### Description
Original file content is shown in the code block below.

### Content

```cs
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models;
/// <summary>
/// Represents information about a temporary table
/// discovered in a SQL Server script.
/// </summary>
public sealed class SqlTemporaryTableInfo
{
    /// <summary>
    /// Gets the temporary table name, including its prefix.
    /// Example: #Products or ##Products.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// Gets a value indicating whether the table is global.
    /// </summary>
    public bool IsGlobal { get; init; }

    /// <summary>
    /// Gets the number of references discovered for this table.
    /// </summary>
    public int ReferenceCount { get; init; }

    /// <summary>
    /// Gets a value indicating whether a CREATE TABLE statement
    /// for this table was discovered.
    /// </summary>
    public bool IsCreated { get; init; }

    /// <summary>
    /// Gets a value indicating whether a DROP TABLE statement
    /// for this table was discovered.
    /// </summary>
    public bool IsDropped { get; init; }
}

```

## File: `Models/SqlTemporaryTableLifecycleIssue.cs`

### Description
Original file content is shown in the code block below.

### Content

```cs
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models
{
    /// <summary>
    /// Defines the types of temporary table lifecycle issues.
    /// </summary>
    public enum SqlTemporaryTableLifecycleIssueType
    {
        ReferenceBeforeCreate,
        ReferenceAfterDrop,
        DuplicateCreate,
        DropBeforeCreate
    }

    /// <summary>
    /// Represents a lifecycle issue discovered for a temporary table.
    /// </summary>
    public sealed class SqlTemporaryTableLifecycleIssue
    {
        /// <summary>
        /// Gets the temporary table name.
        /// </summary>
        public required string TableName { get; init; }

        /// <summary>
        /// Gets the issue type.
        /// </summary>
        public required SqlTemporaryTableLifecycleIssueType IssueType { get; init; }

        /// <summary>
        /// Gets the SQL offset where the issue was detected.
        /// </summary>
        public int StartOffset { get; init; }

        /// <summary>
        /// Gets a description of the issue.
        /// </summary>
        public required string Message { get; init; }
    }
}

```

## File: `Models/SqlTemporaryTableLifecycleResult.cs`

### Description
Original file content is shown in the code block below.

### Content

```cs
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models
{
    /// <summary>
    /// Contains the results of temporary table lifecycle analysis.
    /// </summary>
    public sealed class SqlTemporaryTableLifecycleResult
    {
        /// <summary>
        /// Gets the detected lifecycle issues.
        /// </summary>
        public IReadOnlyList<SqlTemporaryTableLifecycleIssue> Issues { get; init; }
            = Array.Empty<SqlTemporaryTableLifecycleIssue>();

        /// <summary>
        /// Gets a value indicating whether lifecycle analysis found no issues.
        /// </summary>
        public bool IsValid => Issues.Count == 0;
    }
}

```

## File: `Models/SqlVariableDiscoveryResult.cs`

### Description
Original file content is shown in the code block below.

### Content

```cs
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models;

public sealed class SqlVariableDiscoveryResult
{
    public IReadOnlyList<SqlLocalVariable> LocalVariables { get; init; }
        = Array.Empty<SqlLocalVariable>();

    public IReadOnlyList<string> ReferencedVariables { get; init; }
        = Array.Empty<string>();

    public IReadOnlyList<string> UnresolvedVariables { get; init; }
        = Array.Empty<string>();
}
```

## File: `Parsing/AdditionalParameterParser.cs`

### Description
Original file content is shown in the code block below.

### Content

```cs
 
using GenerateDynamicSql.Models;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace GenerateDynamicSql.Parsing;

public sealed class AdditionalParameterParser
{
    public IReadOnlyList<SqlParameterDefinition> Parse(string definitions)
    {
        if (string.IsNullOrWhiteSpace(definitions))
            return Array.Empty<SqlParameterDefinition>();

        var sql = $"CREATE PROCEDURE dbo.__TemporaryProcedure {definitions} AS BEGIN SELECT 1 END";

        var parser = new TSql160Parser(initialQuotedIdentifiers: true);

        using var reader = new StringReader(sql);

        var fragment = parser.Parse(reader, out var errors);

        if (errors.Count > 0)
        {
            var messages = string.Join(
                Environment.NewLine,
                errors.Select(e => $"Line {e.Line}, Column {e.Column}: {e.Message}"));

            throw new ArgumentException(
                $"Invalid parameter definitions:{Environment.NewLine}{messages}",
                nameof(definitions));
        }

        if (fragment is not TSqlScript script)
            throw new InvalidOperationException("Unexpected ScriptDom result.");

        var procedure = script.Batches
            .SelectMany(batch => batch.Statements)
            .OfType<ProcedureStatementBody>()
            .SingleOrDefault();

        if (procedure is null)
            throw new InvalidOperationException(
                "Could not parse parameter definitions.");

        var generator = new Sql160ScriptGenerator();

        return procedure.Parameters
            .Select(parameter =>
            {
                generator.GenerateScript(parameter.DataType, out var dataType);

                string? defaultValue = null;

                if (parameter.Value is not null)
                    generator.GenerateScript(parameter.Value, out defaultValue);

                return new SqlParameterDefinition
                {
                    Name = parameter.VariableName.Value,
                    DataType = dataType,
                    DefaultValue = defaultValue,
                    IsOutput = parameter.Modifier == ParameterModifier.Output
                };
            })
            .ToList();
    }
}
```

## File: `Parsing/SqlBodyExtractor.cs`

### Description
Original file content is shown in the code block below.

### Content

```cs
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

```

## File: `Parsing/SqlParameterExtractor.cs`

### Description
Original file content is shown in the code block below.

### Content

```cs
 
using GenerateDynamicSql.Models;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace GenerateDynamicSql.Parsing;

public sealed class SqlParameterExtractor
{
    public IReadOnlyList<SqlParameterDefinition> Extract(
        TSqlFragment fragment)
    {
        ArgumentNullException.ThrowIfNull(fragment);

        if (fragment is not TSqlScript script)
            throw new ArgumentException(
                "Expected a TSqlScript fragment.",
                nameof(fragment));

        var procedures = script.Batches
            .SelectMany(batch => batch.Statements)
            .OfType<ProcedureStatementBody>()
            .ToList();

        if (procedures.Count == 0)
            return Array.Empty<SqlParameterDefinition>();

        if (procedures.Count != 1)
            throw new NotSupportedException(
                "Only one stored procedure per input script is supported.");

        var procedure = procedures[0];

        return procedure.Parameters
            .Select(parameter => new SqlParameterDefinition
            {
                Name = parameter.VariableName.Value,
                DataType = GenerateDataType(parameter.DataType),
                DefaultValue = parameter.Value?.ScriptTokenStream is not null
                    ? GetFragmentText(parameter.Value)
                    : null,
                IsOutput = parameter.Modifier == ParameterModifier.Output
            })
            .ToList();
    }

    private static string GenerateDataType(DataTypeReference dataType)
    {
        var generator = new Sql160ScriptGenerator();
        generator.GenerateScript(dataType, out var result);

        return result;
    }

    private static string GetFragmentText(TSqlFragment fragment)
    {
        var generator = new Sql160ScriptGenerator();
        generator.GenerateScript(fragment, out var result);

        return result;
    }
}
```

## File: `Parsing/SqlParameterResolver.cs`

### Description
Original file content is shown in the code block below.

### Content

```cs
using GenerateDynamicSql.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Parsing;
/// <summary>
/// یکپارچه‌سازی و تطبیق پارامترها (Parameter Resolution).
/// </summary>
public sealed class SqlParameterResolver
{
    public SqlParameterResolutionResult Resolve(
        SqlVariableDiscoveryResult discovery,
        IReadOnlyList<SqlParameterDefinition> procedureParameters,
        IReadOnlyList<SqlParameterDefinition> additionalParameters)
    {
        ArgumentNullException.ThrowIfNull(discovery);
        ArgumentNullException.ThrowIfNull(procedureParameters);
        ArgumentNullException.ThrowIfNull(additionalParameters);

        var errors = new List<string>();

        var comparer = StringComparer.OrdinalIgnoreCase;

        var localNames = discovery.LocalVariables
            .Select(x => x.Name)
            .ToHashSet(comparer);

        var procedureNames = procedureParameters
            .Select(x => x.Name)
            .ToHashSet(comparer);

        var requiredExternalNames = discovery.ReferencedVariables
            .Where(name =>
                !localNames.Contains(name) &&
                !procedureNames.Contains(name))
            .ToHashSet(comparer);

        // Check duplicate additional definitions.
        var duplicateAdditionalNames = additionalParameters
            .GroupBy(x => x.Name, comparer)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key);

        foreach (var name in duplicateAdditionalNames)
            errors.Add($"Duplicate additional parameter definition: {name}");

        // Additional definitions must not duplicate SP parameters.
        foreach (var parameter in additionalParameters)
        {
            if (procedureNames.Contains(parameter.Name))
            {
                errors.Add(
                    $"Parameter {parameter.Name} is already defined in the stored procedure.");
            }
        }

        var additionalNames = additionalParameters
            .Select(x => x.Name)
            .ToHashSet(comparer);

        // Find missing definitions.
        foreach (var name in requiredExternalNames)
        {
            if (!additionalNames.Contains(name))
            {
                errors.Add(
                    $"No parameter definition was provided for {name}.");
            }
        }

        // Find unnecessary additional definitions.
        foreach (var name in additionalNames)
        {
            if (!requiredExternalNames.Contains(name))
            {
                errors.Add(
                    $"Additional parameter {name} is not referenced in the SQL script.");
            }
        }

        var resolvedParameters = procedureParameters
            .Concat(
                additionalParameters.Where(
                    x => requiredExternalNames.Contains(x.Name)))
            .ToList();

        return new SqlParameterResolutionResult
        {
            Parameters = resolvedParameters,
            Errors = errors
        };
    }
}
```

## File: `Parsing/SqlReturnStatementDetector.cs`

### Description
Original file content is shown in the code block below.

### Content

```cs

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

```

## File: `Parsing/SqlReturnStatementRewriter.cs`

### Description
Original file content is shown in the code block below.

### Content

```cs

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

```

## File: `Parsing/SqlScriptParser.cs`

### Description
Original file content is shown in the code block below.

### Content

```cs
 
using GenerateDynamicSql.Models;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Parsing;

public sealed class SqlScriptParser
{
    public SqlParseResult Parse(SqlInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (string.IsNullOrWhiteSpace(input.Script))
            throw new ArgumentException(
                "SQL script cannot be empty.",
                nameof(input));

        var parser = new TSql160Parser(
            initialQuotedIdentifiers: true);

        using var reader = new StringReader(input.Script);

        var fragment = parser.Parse(reader, out var errors);

        if (errors.Count > 0)
        {
            return new SqlParseResult
            {
                InputType = input.InputType,
                OriginalScript = input.Script,
                SqlBody = string.Empty,
                IsValid = false,
                Errors = errors
                    .Select(e => $"Line {e.Line}, Column {e.Column}: {e.Message}")
                    .ToArray()
            };
        }

        var detectedType = DetectInputType(fragment);

        if (input.InputType != SqlInputType.Auto &&
            input.InputType != detectedType)
        {
            return new SqlParseResult
            {
                InputType = detectedType,
                OriginalScript = input.Script,
                SqlBody = string.Empty,
                IsValid = false,
                Errors = new[]
                {
                    $"Expected {input.InputType}, but detected {detectedType}."
                }
            };
        }


        //var bodyExtractor = new SqlBodyExtractor();

        //var sqlBody = bodyExtractor.ExtractWithRange(
        //    fragment,
        //    input.Script);

        var bodyExtractor = new SqlBodyExtractor();

        string sqlBody;
        int sqlBodyStartOffset = 0;
        int sqlBodyLength = 0;

        if (detectedType == SqlInputType.StoredProcedure)
        {
            var extraction = bodyExtractor.ExtractWithRange(
                fragment,
                input.Script);

            sqlBody = extraction.SqlBody;
            sqlBodyStartOffset = extraction.StartOffset;
            sqlBodyLength = extraction.Length;
        }
        else
        {
            sqlBody = bodyExtractor.Extract(
                fragment,
                input.Script);
        }


        var parameterExtractor = new SqlParameterExtractor();

        var parameters = parameterExtractor.Extract(fragment);


        var variableDiscovery = new SqlVariableDiscovery();
        var variableResult = variableDiscovery.Discover(fragment);

        var additionalParser = new AdditionalParameterParser();

        var additionalParameters = additionalParser.Parse(
            input.AdditionalParameterDefinitions ?? string.Empty);

        var resolver = new SqlParameterResolver();
        var resolutionResult = resolver.Resolve(
            variableResult,
            parameters,
            additionalParameters);

        return new SqlParseResult
        {
            InputType = detectedType,
            OriginalScript = input.Script, 
            Parameters = parameters,
            AdditionalParameters = additionalParameters,
            VariableDiscovery = variableResult,
            ParameterResolution = resolutionResult,

            SqlBody = sqlBody,
            SqlBodyStartOffset = sqlBodyStartOffset,
            SqlBodyLength = sqlBodyLength,
            IsValid = true
        };
    }

    private static SqlInputType DetectInputType(TSqlFragment fragment)
    {
        if (fragment is TSqlScript script)
        {
            var hasProcedure = script.Batches
                .SelectMany(batch => batch.Statements)
                .Any(statement =>
                    statement is CreateProcedureStatement ||
                    statement is AlterProcedureStatement
            || statement is CreateOrAlterProcedureStatement);

            return hasProcedure
                ? SqlInputType.StoredProcedure
                : SqlInputType.Query;
        }

        return SqlInputType.Query;
    }
}

```

## File: `Parsing/SqlVariableDiscovery.cs`

### Description
Original file content is shown in the code block below.

### Content

```cs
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
```
