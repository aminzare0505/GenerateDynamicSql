using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Models.TemporaryTableAnalysis;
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
