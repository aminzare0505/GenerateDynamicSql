using GenerateDynamicSql.Models.TemporaryTableAnalysis;
using GenerateDynamicSql.Models.TemporaryTableAnalysis.Results;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Analysis.TemporaryTables
{

    /// <summary>
    /// Analyzes read and write operations performed on temporary tables.
    /// </summary>
    public sealed class SqlTemporaryTableUsageAnalyzer
    {
        /// <summary>
        /// Analyzes temporary table usage based on the specified analysis result.
        /// </summary>
        /// <param name="analysisResult">The temporary table analysis result.</param>
        /// <returns>The temporary table usage analysis result.</returns>
        public SqlTemporaryTableUsageAnalysisResult Analyze(
            SqlTemporaryTableAnalysisResult analysisResult)
        {
            ArgumentNullException.ThrowIfNull(analysisResult);

            var states = new Dictionary<string, UsageState>(
                StringComparer.OrdinalIgnoreCase);

            foreach (var table in analysisResult.Tables)
            {
                states[table.Name] = new UsageState
                {
                    IsCreated = table.IsCreated,
                    IsDropped = table.IsDropped
                };
            }

            foreach (var sqlEvent in analysisResult.Events)
            {
                if (!states.TryGetValue(sqlEvent.TableName, out var state))
                {
                    state = new UsageState();
                    states[sqlEvent.TableName] = state;
                }

                switch (sqlEvent.EventType)
                {
                    case SqlTemporaryTableEventType.Create:
                        state.IsCreated = true;
                        break;

                    case SqlTemporaryTableEventType.SelectInto:
                        state.IsCreated = true;
                        state.IsWritten = true;
                        state.WriteReferenceCount++;
                        break;

                    case SqlTemporaryTableEventType.Drop:
                        state.IsDropped = true;
                        break;

                    case SqlTemporaryTableEventType.Reference:
                        AnalyzeReference(sqlEvent, state);
                        break;
                }
            }

            var tables = states.Select(x =>
                new SqlTemporaryTableUsageInfo
                {
                    TableName = x.Key,
                    IsCreated = x.Value.IsCreated,
                    IsRead = x.Value.IsRead,
                    IsWritten = x.Value.IsWritten,
                    IsDropped = x.Value.IsDropped,
                    ReadReferenceCount = x.Value.ReadReferenceCount,
                    WriteReferenceCount = x.Value.WriteReferenceCount
                }).ToList();

            return new SqlTemporaryTableUsageAnalysisResult
            {
                Tables = tables
            };
        }

        /// <summary>
        /// Analyzes a temporary table reference.
        /// </summary>
        /// <param name="sqlEvent">The temporary table event.</param>
        /// <param name="state">The current usage state.</param>
        private static void AnalyzeReference(
      SqlTemporaryTableEvent sqlEvent,
      UsageState state)
        {
            if (sqlEvent.Role == SqlTemporaryTableReferenceRole.Target)
            {
                state.IsWritten = true;
                state.WriteReferenceCount++;
                return;
            }

            if (sqlEvent.Role == SqlTemporaryTableReferenceRole.Source ||
                sqlEvent.Role == SqlTemporaryTableReferenceRole.Read ||
                sqlEvent.OperationType == SqlTemporaryTableOperationType.Select)
            {
                state.IsRead = true;
                state.ReadReferenceCount++;
            }
        }

        /// <summary>
        /// Stores the mutable usage state of a temporary table during analysis.
        /// </summary>
        private sealed class UsageState
        {
            public bool IsCreated { get; set; }
            public bool IsRead { get; set; }
            public bool IsWritten { get; set; }
            public bool IsDropped { get; set; }
            public int ReadReferenceCount { get; set; }
            public int WriteReferenceCount { get; set; }
        }
    }

}
