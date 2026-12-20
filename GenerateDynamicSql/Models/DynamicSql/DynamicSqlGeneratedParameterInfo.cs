using GenerateDynamicSql.Models.Join;

namespace GenerateDynamicSql.Models.DynamicSql
{
    /// <summary>
    /// Generator-specific metadata for a procedure parameter declared and
    /// bound in the generated <c>sys.sp_executesql</c> call.
    /// </summary>
    public sealed class DynamicSqlGeneratedParameterInfo
    {
        /// <summary>
        /// Gets the parameter name including the leading <c>@</c> marker.
        /// </summary>
        public required string Name { get; init; }

        /// <summary>
        /// Gets the source parameter kind.
        /// </summary>
        public SqlParameterKind SourceKind { get; init; }
            = SqlParameterKind.ProcedureParameter;

        /// <summary>
        /// Gets the full SQL data type declaration emitted for the parameter,
        /// including length, MAX, precision, and scale where applicable.
        /// </summary>
        public required string DataType { get; init; }

        /// <summary>
        /// Gets the declared length for length-bearing types when available.
        /// A value of -1 represents MAX when <see cref="IsMaxLength"/> is
        /// <see langword="true"/>.
        /// </summary>
        public int? Length { get; init; }

        /// <summary>
        /// Gets whether the declared length is MAX.
        /// </summary>
        public bool IsMaxLength { get; init; }

        /// <summary>
        /// Gets the declared precision when applicable.
        /// </summary>
        public int? Precision { get; init; }

        /// <summary>
        /// Gets the declared scale when applicable.
        /// </summary>
        public int? Scale { get; init; }

        /// <summary>
        /// Gets whether the parameter is declared and bound as
        /// <c>OUTPUT</c>.
        /// </summary>
        public bool IsOutput { get; init; }

        /// <summary>
        /// Gets whether the parameter is declared in the generated dynamic SQL
        /// parameter definitions.
        /// </summary>
        public bool IsDeclared { get; init; }

        /// <summary>
        /// Gets whether the parameter is bound in the generated
        /// <c>sys.sp_executesql</c> call.
        /// </summary>
        public bool IsBound { get; init; }
    }
}
