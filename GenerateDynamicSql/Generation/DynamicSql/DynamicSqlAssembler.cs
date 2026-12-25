using System.Text;
using GenerateDynamicSql.Models.DynamicSql;

namespace GenerateDynamicSql.Generation.DynamicSql
{
    internal sealed class DynamicSqlAssemblyResult
    {
        public required string GeneratedSql { get; init; }

        public required string WrapperText { get; init; }

        public required int HeaderLength { get; init; }

        public required int WrapperStartOffset { get; init; }

        public required int WrapperLength { get; init; }

        public required int BodyLiteralStartOffset { get; init; }

        public required int BodyLiteralLength { get; init; }

        public required int DefinitionsLiteralStartOffset { get; init; }

        public required int DefinitionsLiteralLength { get; init; }

        public required int SuffixStartOffset { get; init; }

        public required string BodyLiteralExpression { get; init; }

        public required string DefinitionsLiteralExpression { get; init; }

        public required IReadOnlyList<DynamicSqlSourceMapping> SourceMappings { get; init; }
    }

    /// <summary>
    /// Deterministically assembles the final script from validated preserved
    /// header/body/suffix slices and a fresh trusted wrapper. Only the body
    /// region is replaced; the body text itself is transported as an
    /// escaped, max-typed national string literal expression whose decoded
    /// value is exactly the original body slice.
    /// </summary>
    internal sealed class DynamicSqlAssembler
    {
        private const int MaxLiteralChunkLength = 4000;
        private const string NewLine = "\r\n";

        public DynamicSqlAssemblyResult Assemble(
            DynamicSqlStructurePlan structurePlan,
            DynamicSqlParameterPlan parameterPlan,
            DynamicSqlGenerationOptions options)
        {
            var sb = new StringBuilder();
            var hasParameters = parameterPlan.Parameters.Count > 0;

            sb.Append(NewLine);
            AppendVariableDeclaration(sb, parameterPlan.SqlVariableName);
            sb.Append(NewLine);

            if (hasParameters)
            {
                if (string.IsNullOrWhiteSpace(parameterPlan.ParametersVariableName))
                {
                    throw new InvalidOperationException(
                        "A parameter plan with parameters must allocate a parameter-definitions variable name.");
                }

                AppendVariableDeclaration(sb, parameterPlan.ParametersVariableName!);
                sb.Append(NewLine);
            }

            sb.Append("SET ");
            sb.Append(parameterPlan.SqlVariableName);
            sb.Append(" = ");

            var bodyLiteralStartInWrapper = sb.Length;
            AppendNationalLiteralExpression(
                sb,
                structurePlan.Body,
                options.ChunkLargeSqlLiterals);
            var bodyLiteralEndInWrapper = sb.Length;
            var bodyLiteralExpression = sb.ToString(
                bodyLiteralStartInWrapper,
                bodyLiteralEndInWrapper - bodyLiteralStartInWrapper);

            sb.Append(';');
            sb.Append(NewLine);

            var definitionsLiteralStartInWrapper = 0;
            var definitionsLiteralLength = 0;
            var definitionsLiteralExpression = string.Empty;

            if (hasParameters)
            {
                sb.Append("SET ");
                sb.Append(parameterPlan.ParametersVariableName);
                sb.Append(" = ");

                definitionsLiteralStartInWrapper = sb.Length;
                AppendNationalLiteralExpression(
                    sb,
                    parameterPlan.DefinitionsText,
                    options.ChunkLargeSqlLiterals);
                definitionsLiteralLength =
                    sb.Length - definitionsLiteralStartInWrapper;
                definitionsLiteralExpression = sb.ToString(
                    definitionsLiteralStartInWrapper,
                    definitionsLiteralLength);
                sb.Append(';');
                sb.Append(NewLine);
            }

            sb.Append("EXEC sys.sp_executesql ");
            sb.Append(parameterPlan.SqlVariableName);

            if (hasParameters)
            {
                sb.Append(", ");
                sb.Append(parameterPlan.ParametersVariableName);
                sb.Append(", ");
                sb.Append(parameterPlan.BindingsText);
            }

            sb.Append(';');
            sb.Append(NewLine);

            var wrapperText = sb.ToString();
            var generatedSql =
                structurePlan.Header + wrapperText + structurePlan.Suffix;

            var mappings = new List<DynamicSqlSourceMapping>();

            if (options.IncludeSourceMappings)
            {
                mappings.Add(new DynamicSqlSourceMapping
                {
                    Kind = DynamicSqlSourceMappingKind.PreservedHeader,
                    OriginalStartOffset = 0,
                    OriginalLength = structurePlan.Header.Length,
                    GeneratedStartOffset = 0,
                    GeneratedLength = structurePlan.Header.Length
                });

                mappings.Add(new DynamicSqlSourceMapping
                {
                    Kind = DynamicSqlSourceMappingKind.GeneratedWrapper,
                    OriginalStartOffset = null,
                    OriginalLength = null,
                    GeneratedStartOffset = structurePlan.Header.Length,
                    GeneratedLength = wrapperText.Length
                });

                mappings.Add(new DynamicSqlSourceMapping
                {
                    Kind = DynamicSqlSourceMappingKind.PreservedBodyEmbedded,
                    OriginalStartOffset = structurePlan.BodyStartOffset,
                    OriginalLength = structurePlan.BodyLength,
                    GeneratedStartOffset =
                        structurePlan.Header.Length + bodyLiteralStartInWrapper,
                    GeneratedLength =
                        bodyLiteralEndInWrapper - bodyLiteralStartInWrapper
                });

                if (structurePlan.Suffix.Length > 0)
                {
                    mappings.Add(new DynamicSqlSourceMapping
                    {
                        Kind = DynamicSqlSourceMappingKind.PreservedSuffix,
                        OriginalStartOffset = structurePlan.SuffixStartOffset,
                        OriginalLength = structurePlan.SuffixLength,
                        GeneratedStartOffset =
                            structurePlan.Header.Length + wrapperText.Length,
                        GeneratedLength = structurePlan.Suffix.Length
                    });
                }
            }

            return new DynamicSqlAssemblyResult
            {
                GeneratedSql = generatedSql,
                WrapperText = wrapperText,
                HeaderLength = structurePlan.Header.Length,
                WrapperStartOffset = structurePlan.Header.Length,
                WrapperLength = wrapperText.Length,
                BodyLiteralStartOffset =
                    structurePlan.Header.Length + bodyLiteralStartInWrapper,
                BodyLiteralLength =
                    bodyLiteralEndInWrapper - bodyLiteralStartInWrapper,
                DefinitionsLiteralStartOffset =
                    structurePlan.Header.Length + definitionsLiteralStartInWrapper,
                DefinitionsLiteralLength = definitionsLiteralLength,
                SuffixStartOffset =
                    structurePlan.Header.Length + wrapperText.Length,
                BodyLiteralExpression = bodyLiteralExpression,
                DefinitionsLiteralExpression = definitionsLiteralExpression,
                SourceMappings = mappings
            };
        }

        private static void AppendVariableDeclaration(
            StringBuilder sb,
            string variableName)
        {
            sb.Append("DECLARE ");
            sb.Append(variableName);
            sb.Append(" NVARCHAR(MAX);");
        }

        internal static void AppendNationalLiteralExpression(
            StringBuilder sb,
            string value,
            bool chunkLargeLiterals,
            int maxChunkLength = MaxLiteralChunkLength)
        {
            if (value.Length == 0)
            {
                sb.Append("CAST(N'' AS NVARCHAR(MAX))");
                return;
            }

            var start = 0;
            var first = true;

            while (start < value.Length)
            {
                var remaining = value.Length - start;
                var length = chunkLargeLiterals
                    ? Math.Min(maxChunkLength, remaining)
                    : remaining;
                var end = start + length;

                if (chunkLargeLiterals &&
                    end < value.Length &&
                    end - start > 1 &&
                    char.IsHighSurrogate(value[end - 1]) &&
                    char.IsLowSurrogate(value[end]))
                {
                    end--;
                }

                if (!first)
                    sb.Append(" + ");

                // SQL Server derives the result type of a concatenation from
                // its operands. Concatenating bounded non-MAX national
                // literals produces a bounded nvarchar result that is capped at
                // the non-LOB limit (4000 UTF-16 code units) and can truncate
                // silently before assignment to an NVARCHAR(MAX) variable.
                // Casting the first operand makes the entire left-associative
                // concatenation expression NVARCHAR(MAX) throughout.
                sb.Append(first ? "CAST(N'" : "N'");
                for (var i = start; i < end; i++)
                {
                    var c = value[i];
                    if (c == '\'')
                        sb.Append("''");
                    else
                        sb.Append(c);
                }
                sb.Append(first ? "' AS NVARCHAR(MAX))" : "'");

                first = false;
                start = end;
            }
        }
    }
}
