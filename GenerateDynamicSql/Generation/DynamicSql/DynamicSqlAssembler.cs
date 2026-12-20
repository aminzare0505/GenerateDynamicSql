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

        public required int SuffixStartOffset { get; init; }

        public required string BodyLiteralExpression { get; init; }

        public required string DefinitionsLiteralExpression { get; init; }

        public required IReadOnlyList<DynamicSqlSourceMapping> SourceMappings { get; init; }
    }

    /// <summary>
    /// Deterministically assembles the final script from validated preserved
    /// header/body/suffix slices and a fresh trusted wrapper. Only the body
    /// region is replaced; the body text itself is transported as escaped
    /// national string literal(s) whose decoded value is exactly the original
    /// body slice.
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

            sb.Append(NewLine);
            sb.Append("DECLARE ");
            sb.Append(parameterPlan.SqlVariableName);
            sb.Append(" NVARCHAR(MAX);");
            sb.Append(NewLine);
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
            sb.Append("EXEC sys.sp_executesql ");
            sb.Append(parameterPlan.SqlVariableName);

            var definitionsLiteralExpression = string.Empty;

            if (parameterPlan.Parameters.Count > 0)
            {
                sb.Append(", ");

                var definitionsStart = sb.Length;
                AppendNationalLiteralExpression(
                    sb,
                    parameterPlan.DefinitionsText,
                    options.ChunkLargeSqlLiterals);
                definitionsLiteralExpression = sb.ToString(
                    definitionsStart,
                    sb.Length - definitionsStart);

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
                SuffixStartOffset =
                    structurePlan.Header.Length + wrapperText.Length,
                BodyLiteralExpression = bodyLiteralExpression,
                DefinitionsLiteralExpression = definitionsLiteralExpression,
                SourceMappings = mappings
            };
        }

        internal static void AppendNationalLiteralExpression(
            StringBuilder sb,
            string value,
            bool chunkLargeLiterals,
            int maxChunkLength = MaxLiteralChunkLength)
        {
            if (value.Length == 0)
            {
                sb.Append("N''");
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

                sb.Append("N'");
                for (var i = start; i < end; i++)
                {
                    var c = value[i];
                    if (c == '\'')
                        sb.Append("''");
                    else
                        sb.Append(c);
                }
                sb.Append('\'');

                first = false;
                start = end;
            }
        }
    }
}
