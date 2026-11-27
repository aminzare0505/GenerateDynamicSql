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
