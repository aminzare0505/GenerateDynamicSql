# Project Structure Documentation

## Project Details

- Root: `GenerateDynamicSql/`
- Generated: 2026-11-28 19:20:19 +03:30

## Directory and File Tree

GenerateDynamicSql/
├── Analysis/ (1 files)
│   ├── TemporaryTables/ (2 files)
│   │   ├── SqlTemporaryTableAnalyzer.cs
│   │   └── SqlTemporaryTableLifecycleAnalyzer.cs
│   └── SqlTextHelper.cs
├── Generation/ (3 files)
│   ├── DynamicSqlBuilder.cs
│   ├── DynamicSqlGenerator.cs
│   └── StoredProcedureDynamicSqlGenerator.cs
├── Models/ (13 files)
│   ├── DynamicSqlResult.cs
│   ├── SqlBodyExtractionResult.cs
│   ├── SqlInput.cs
│   ├── SqlLocalVariable.cs
│   ├── SqlParameterDefinition.cs
│   ├── SqlParameterResolutionResult.cs
│   ├── SqlParseResult.cs
│   ├── SqlTemporaryTableAnalysisResult.cs
│   ├── SqlTemporaryTableEvent.cs
│   ├── SqlTemporaryTableInfo.cs
│   ├── SqlTemporaryTableLifecycleIssue.cs
│   ├── SqlTemporaryTableLifecycleResult.cs
│   └── SqlVariableDiscoveryResult.cs
├── Parsing/ (8 files)
│   ├── AdditionalParameterParser.cs
│   ├── SqlBodyExtractor.cs
│   ├── SqlParameterExtractor.cs
│   ├── SqlParameterResolver.cs
│   ├── SqlReturnStatementDetector.cs
│   ├── SqlReturnStatementRewriter.cs
│   ├── SqlScriptParser.cs
│   └── SqlVariableDiscovery.cs
├── GenerateDynamicSql.csproj
└── GenerateProjectDocs.bat

## Classes and Functions by File

### File: `Analysis/TemporaryTables/SqlTemporaryTableAnalyzer.cs`
- **Classes and types:**
  - `SqlTemporaryTableAnalyzer` — Type declared in this file
  - `TemporaryTableVisitor` — Type declared in this file
  - `AliasTableReferenceVisitor` — Type declared in this file
  - `TemporaryTableState` — Type declared in this file
- **Functions and methods:** Analyze, ExplicitVisit, AddEvent, ResolveModificationTarget, GetOrCreate, GetTemporaryTableName
- **Key imports:** `using GenerateDynamicSql.Models;`; `using Microsoft.SqlServer.TransactSql.ScriptDom;`

### File: `Analysis/TemporaryTables/SqlTemporaryTableLifecycleAnalyzer.cs`
- **Classes and types:**
  - `SqlTemporaryTableLifecycleAnalyzer` — Type declared in this file
    - Methods: Analyze
- **Functions and methods:** Analyze
- **Key imports:** `using GenerateDynamicSql.Models;`; `using System;`; `using System.Collections.Generic;`; `using System.Linq;`; `using System.Text;`; `using System.Threading.Tasks;`

### File: `Analysis/SqlTextHelper.cs`
- **Classes and types:**
  - `SqlTextHelper` — Type declared in this file
- **Functions and methods:** None found
- **Key imports:** `using System;`; `using System.Collections.Generic;`; `using System.Linq;`; `using System.Text;`; `using System.Threading.Tasks;`

### File: `Generation/DynamicSqlBuilder.cs`
- **Classes and types:**
  - `DynamicSqlBuilder` — Type declared in this file
- **Functions and methods:** None found
- **Key imports:** `using System;`; `using System.Collections.Generic;`; `using System.Linq;`; `using System.Text;`; `using System.Text.RegularExpressions;`; `using System.Threading.Tasks;`

### File: `Generation/DynamicSqlGenerator.cs`
- **Classes and types:**
  - `DynamicSqlGenerator` — Type declared in this file
    - Methods: Generate, BuildParameterDefinitions, BuildParameterBindings, EscapeSqlString
- **Functions and methods:** Generate, BuildParameterDefinitions, BuildParameterBindings, EscapeSqlString
- **Key imports:** `using GenerateDynamicSql.Models;`; `using System;`; `using System.Collections.Generic;`; `using System.Linq;`; `using System.Text;`; `using System.Threading.Tasks;`

### File: `Generation/StoredProcedureDynamicSqlGenerator.cs`
- **Classes and types:**
  - `StoredProcedureDynamicSqlGenerator` — Type declared in this file
  - `StoredProcedureDynamicSqlGeneratorOld` — Type declared in this file
- **Functions and methods:** Generate, BuildParameterDefinitions, BuildParameterBindings, AppendParameter, GenerateUniqueVariableName, EscapeSqlString
- **Key imports:** `using GenerateDynamicSql.Models;`; `using GenerateDynamicSql.Parsing;`; `using System;`; `using System.Collections.Generic;`; `using System.Linq;`; `using System.Text;`; `using System.Threading.Tasks;`

### File: `Models/DynamicSqlResult.cs`
- **Classes and types:**
  - `DynamicSqlResult` — Type declared in this file
- **Functions and methods:** None found
- **Key imports:** `using System;`; `using System.Collections.Generic;`; `using System.Linq;`; `using System.Text;`; `using System.Threading.Tasks;`

### File: `Models/SqlBodyExtractionResult.cs`
- **Classes and types:**
  - `SqlBodyExtractionResult` — Type declared in this file
- **Functions and methods:** None found
- **Key imports:** `using System;`; `using System.Collections.Generic;`; `using System.Linq;`; `using System.Text;`; `using System.Threading.Tasks;`

### File: `Models/SqlInput.cs`
- **Classes and types:**
  - `SqlInput` — Type declared in this file
  - `SqlInputType` — Type declared in this file
- **Functions and methods:** None found
- **Key imports:** `using System;`; `using System.Collections.Generic;`; `using System.Linq;`; `using System.Text;`; `using System.Threading.Tasks;`

### File: `Models/SqlLocalVariable.cs`
- **Classes and types:**
  - `SqlLocalVariable` — Type declared in this file
- **Functions and methods:** None found
- **Key imports:** `using System;`; `using System.Collections.Generic;`; `using System.Linq;`; `using System.Text;`; `using System.Threading.Tasks;`

### File: `Models/SqlParameterDefinition.cs`
- **Classes and types:**
  - `SqlParameterDefinition` — Type declared in this file
- **Functions and methods:** None found
- **Key imports:** `using System;`; `using System.Collections.Generic;`; `using System.Linq;`; `using System.Text;`; `using System.Threading.Tasks;`

### File: `Models/SqlParameterResolutionResult.cs`
- **Classes and types:**
  - `SqlParameterResolutionResult` — Type declared in this file
- **Functions and methods:** None found
- **Key imports:** `using System;`; `using System.Collections.Generic;`; `using System.Linq;`; `using System.Text;`; `using System.Threading.Tasks;`

### File: `Models/SqlParseResult.cs`
- **Classes and types:**
  - `SqlParseResult` — Type declared in this file
- **Functions and methods:** None found
- **Key imports:** `using GenerateDynamicSql.Models;`; `using System;`; `using System.Collections.Generic;`; `using System.Linq;`; `using System.Text;`; `using System.Threading.Tasks;`

### File: `Models/SqlTemporaryTableAnalysisResult.cs`
- **Classes and types:**
  - `SqlTemporaryTableAnalysisResult` — Type declared in this file
- **Functions and methods:** None found
- **Key imports:** `using System;`; `using System.Collections.Generic;`; `using System.Linq;`; `using System.Text;`; `using System.Threading.Tasks;`

### File: `Models/SqlTemporaryTableEvent.cs`
- **Classes and types:**
  - `SqlTemporaryTableEventType` — Type declared in this file
  - `SqlTemporaryTableOperationType` — Type declared in this file
  - `SqlTemporaryTableEvent` — Type declared in this file
- **Functions and methods:** None found
- **Key imports:** `using System;`; `using System.Collections.Generic;`; `using System.Linq;`; `using System.Text;`; `using System.Threading.Tasks;`

### File: `Models/SqlTemporaryTableInfo.cs`
- **Classes and types:**
  - `SqlTemporaryTableInfo` — Type declared in this file
- **Functions and methods:** None found
- **Key imports:** `using System;`; `using System.Collections.Generic;`; `using System.Linq;`; `using System.Text;`; `using System.Threading.Tasks;`

### File: `Models/SqlTemporaryTableLifecycleIssue.cs`
- **Classes and types:**
  - `SqlTemporaryTableLifecycleIssueType` — Type declared in this file
  - `SqlTemporaryTableLifecycleIssue` — Type declared in this file
- **Functions and methods:** None found
- **Key imports:** `using System;`; `using System.Collections.Generic;`; `using System.Linq;`; `using System.Text;`; `using System.Threading.Tasks;`

### File: `Models/SqlTemporaryTableLifecycleResult.cs`
- **Classes and types:**
  - `SqlTemporaryTableLifecycleResult` — Type declared in this file
- **Functions and methods:** None found
- **Key imports:** `using System;`; `using System.Collections.Generic;`; `using System.Linq;`; `using System.Text;`; `using System.Threading.Tasks;`

### File: `Models/SqlVariableDiscoveryResult.cs`
- **Classes and types:**
  - `SqlVariableDiscoveryResult` — Type declared in this file
- **Functions and methods:** None found
- **Key imports:** `using System;`; `using System.Collections.Generic;`; `using System.Linq;`; `using System.Text;`; `using System.Threading.Tasks;`

### File: `Parsing/AdditionalParameterParser.cs`
- **Classes and types:**
  - `AdditionalParameterParser` — Type declared in this file
    - Methods: Parse
- **Functions and methods:** Parse
- **Key imports:** `using GenerateDynamicSql.Models;`; `using Microsoft.SqlServer.TransactSql.ScriptDom;`

### File: `Parsing/SqlBodyExtractor.cs`
- **Classes and types:**
  - `SqlBodyExtractor` — Type declared in this file
    - Methods: Extract, ExtractWithRange, ExtractWithRangeOld
- **Functions and methods:** Extract, ExtractWithRange, ExtractWithRangeOld
- **Key imports:** `using GenerateDynamicSql.Models;`; `using Microsoft.SqlServer.TransactSql.ScriptDom;`; `using System.Linq;`

### File: `Parsing/SqlParameterExtractor.cs`
- **Classes and types:**
  - `SqlParameterExtractor` — Type declared in this file
    - Methods: Extract, GenerateDataType, GetFragmentText
- **Functions and methods:** Extract, GenerateDataType, GetFragmentText
- **Key imports:** `using GenerateDynamicSql.Models;`; `using Microsoft.SqlServer.TransactSql.ScriptDom;`

### File: `Parsing/SqlParameterResolver.cs`
- **Classes and types:**
  - `SqlParameterResolver` — Type declared in this file
    - Methods: Resolve
- **Functions and methods:** Resolve
- **Key imports:** `using GenerateDynamicSql.Models;`; `using System;`; `using System.Collections.Generic;`; `using System.Linq;`; `using System.Text;`; `using System.Threading.Tasks;`

### File: `Parsing/SqlReturnStatementDetector.cs`
- **Classes and types:**
  - `SqlReturnStatementDetector` — Type declared in this file
  - `ReturnStatementVisitor` — Type declared in this file
- **Functions and methods:** ContainsReturn, ExplicitVisit
- **Key imports:** `using Microsoft.SqlServer.TransactSql.ScriptDom;`

### File: `Parsing/SqlReturnStatementRewriter.cs`
- **Classes and types:**
  - `SqlReturnStatementRewriter` — Type declared in this file
  - `ReturnStatementVisitor` — Type declared in this file
  - `Replacement` — Type declared in this file
- **Functions and methods:** Rewrite, ExplicitVisit
- **Key imports:** `using Microsoft.SqlServer.TransactSql.ScriptDom;`; `using System.Text;`

### File: `Parsing/SqlScriptParser.cs`
- **Classes and types:**
  - `SqlScriptParser` — Type declared in this file
    - Methods: Parse, DetectInputType
- **Functions and methods:** Parse, DetectInputType
- **Key imports:** `using GenerateDynamicSql.Models;`; `using Microsoft.SqlServer.TransactSql.ScriptDom;`; `using System;`; `using System.Collections.Generic;`; `using System.Linq;`; `using System.Text;`; `using System.Threading.Tasks;`

### File: `Parsing/SqlVariableDiscovery.cs`
- **Classes and types:**
  - `SqlVariableDiscovery` — Type declared in this file
  - `VariableVisitor` — Type declared in this file
- **Functions and methods:** Discover, GenerateDataType, ExplicitVisit
- **Key imports:** `using GenerateDynamicSql.Models;`; `using Microsoft.SqlServer.TransactSql.ScriptDom;`; `using System;`; `using System.Collections.Generic;`; `using System.Linq;`; `using System.Text;`; `using System.Threading.Tasks;`

### File: `GenerateDynamicSql.csproj`
- **Classes and types:**
  - None found
- **Functions and methods:** None found
- **Key imports:** None found

## Statistics

- Total directories: 5
- Total files: 29
- Code files by extension:
  - `.cs`: 27
  - `.csproj`: 1
- Classes and types: 39
- Functions and methods: 34
