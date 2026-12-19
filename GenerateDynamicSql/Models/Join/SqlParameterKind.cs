namespace GenerateDynamicSql.Models.Join
{
    /// <summary>
    /// Identifies how a parameter or variable name was discovered during
    /// analysis.
    /// </summary>
    public enum SqlParameterKind
    {
        /// <summary>
        /// The parameter kind could not be determined.
        /// </summary>
        Unknown,

        /// <summary>
        /// A stored procedure parameter declaration.
        /// </summary>
        ProcedureParameter,

        /// <summary>
        /// A local variable declared with DECLARE.
        /// </summary>
        LocalVariable,

        /// <summary>
        /// A table variable declared with DECLARE @name TABLE (...).
        /// </summary>
        TableVariable,

        /// <summary>
        /// A variable or parameter reference without a matching declaration
        /// in the analyzed fragment.
        /// </summary>
        ReferenceOnly
    }
}
