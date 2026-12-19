namespace GenerateDynamicSql.Models.Join
{
    /// <summary>
    /// Describes a parameter or variable declaration and its usage
    /// dependencies discovered in the analyzed SQL.
    /// </summary>
    public sealed class SqlParameterAnalysisInfo
    {
        /// <summary>
        /// Gets the parameter or variable name, including the leading marker
        /// as written in SQL.
        /// </summary>
        public required string Name { get; init; }

        /// <summary>
        /// Gets the declaration or reference kind.
        /// </summary>
        public SqlParameterKind Kind { get; init; }
            = SqlParameterKind.Unknown;

        /// <summary>
        /// Gets whether a declaration for this name was found in the analyzed
        /// fragment.
        /// </summary>
        public bool IsDeclared { get; init; }

        /// <summary>
        /// Gets the SQL data type text when available.
        /// </summary>
        public string? DataType { get; init; }

        /// <summary>
        /// Gets the declared length for length-bearing types when available.
        /// A value of -1 represents MAX when <see cref="IsMaxLength"/> is true.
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
        /// Gets the declared default value text when available.
        /// </summary>
        public string? DefaultValue { get; init; }

        /// <summary>
        /// Gets whether the parameter is declared as OUTPUT.
        /// </summary>
        public bool IsOutput { get; init; }

        /// <summary>
        /// Gets explicit nullability when present in the declaration.
        /// </summary>
        public bool? IsNullable { get; init; }

        /// <summary>
        /// Gets the usage occurrences of this parameter or variable.
        /// </summary>
        public IReadOnlyList<SqlParameterUsageInfo> Usages { get; init; }
            = Array.Empty<SqlParameterUsageInfo>();

        /// <summary>
        /// Gets the identifiers of predicates that reference this parameter,
        /// including logical group predicates that contain it.
        /// </summary>
        public IReadOnlyList<int> DependentPredicateIds { get; init; }
            = Array.Empty<int>();

        /// <summary>
        /// Gets the identifiers of analyzed query fragments that reference
        /// this parameter.
        /// </summary>
        public IReadOnlyList<int> DependentFragmentIds { get; init; }
            = Array.Empty<int>();

        /// <summary>
        /// Gets whether a referenced predicate is recognized as a candidate
        /// optional SQL fragment controlled by this parameter.
        /// </summary>
        public bool CanMakePredicateOptional { get; init; }
    }
}
