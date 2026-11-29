# Combined Files: `.cs`

Each section identifies the original file, followed by its content in a separate code block.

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
