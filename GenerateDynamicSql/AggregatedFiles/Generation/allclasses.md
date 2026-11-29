# Classes and Types in This Project Directory

Classes are grouped by their source directory. Descriptions and source code are in separate sections.

## File: `Generation/DynamicSqlBuilder.cs`

### Types

- `class` `DynamicSqlBuilder`

### Source code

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

### Types

- `class` `DynamicSqlGenerator`

### Source code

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

### Types

- `class` `StoredProcedureDynamicSqlGenerator`
- `class` `StoredProcedureDynamicSqlGeneratorOld`

### Source code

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
