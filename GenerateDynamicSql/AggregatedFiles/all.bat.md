# Combined Files: `.bat`

Each section identifies the original file, followed by its content in a separate code block.

## File: `GenerateProjectDocs.bat`

### Description
Original file content is shown in the code block below.

### Content

```bat
@echo off
setlocal

rem Set PROJECT_TREE_TOOL_PROJECT to the tool's .csproj path to override this default.
set "TOOL_PROJECT=%PROJECT_TREE_TOOL_PROJECT%"
if not defined TOOL_PROJECT set "TOOL_PROJECT=H:\AiProjects\GetProjectTree\ProjectTree\ProjectTree.csproj"

if not exist "%TOOL_PROJECT%" (
    echo Project Tree tool not found:
    echo   "%TOOL_PROJECT%"
    echo Edit TOOL_PROJECT in this file or set PROJECT_TREE_TOOL_PROJECT.
    pause
    exit /b 2
)

dotnet run --project "%TOOL_PROJECT%" -- --generate --root "%~dp0"
if errorlevel 1 (
    echo Documentation generation failed.
) else (
    echo Documentation updated in "%~dp0".
)
pause

```
