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
