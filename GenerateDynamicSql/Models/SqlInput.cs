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