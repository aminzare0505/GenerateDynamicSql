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
