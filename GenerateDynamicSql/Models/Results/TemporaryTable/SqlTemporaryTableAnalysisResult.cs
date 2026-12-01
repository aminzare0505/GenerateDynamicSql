using GenerateDynamicSql.Models.TemporaryTableAnalysis;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models.Results.TemporaryTable;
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
