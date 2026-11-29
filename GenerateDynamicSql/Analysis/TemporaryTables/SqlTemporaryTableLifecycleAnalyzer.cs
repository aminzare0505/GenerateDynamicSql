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
    /// Analyzes temporary table lifecycle events and detects invalid usage order.
    /// </summary>
    public sealed class SqlTemporaryTableLifecycleAnalyzer
    {
        /// <summary>
        /// Analyzes temporary table lifecycle events.
        /// </summary>
        /// <param name="events">The lifecycle events ordered by SQL offset.</param>
        /// <returns>The lifecycle analysis result.</returns>
        public SqlTemporaryTableLifecycleResult Analyze(
            IReadOnlyList<SqlTemporaryTableEvent> events)
        {
            ArgumentNullException.ThrowIfNull(events);

            var issues = new List<SqlTemporaryTableLifecycleIssue>();

            var states = new Dictionary<string, bool>(
                StringComparer.OrdinalIgnoreCase);

            foreach (var item in events.OrderBy(x => x.StartOffset))
            {
                states.TryGetValue(item.TableName, out var isCreated);

                switch (item.EventType)
                {
                    case SqlTemporaryTableEventType.Create:
                    case SqlTemporaryTableEventType.SelectInto:

                        if (isCreated)
                        {
                            issues.Add(new SqlTemporaryTableLifecycleIssue
                            {
                                TableName = item.TableName,
                                IssueType = SqlTemporaryTableLifecycleIssueType.DuplicateCreate,
                                StartOffset = item.StartOffset,
                                Message = $"Temporary table '{item.TableName}' is created more than once without being dropped."
                            });
                        }
                        else
                        {
                            states[item.TableName] = true;
                        }

                        break;

                    case SqlTemporaryTableEventType.Reference:

                        if (!isCreated)
                        {
                            var wasDropped = events.Any(x =>
                                string.Equals(
                                    x.TableName,
                                    item.TableName,
                                    StringComparison.OrdinalIgnoreCase) &&
                                x.EventType == SqlTemporaryTableEventType.Drop &&
                                x.StartOffset < item.StartOffset);

                            issues.Add(new SqlTemporaryTableLifecycleIssue
                            {
                                TableName = item.TableName,
                                IssueType = wasDropped
                                    ? SqlTemporaryTableLifecycleIssueType.ReferenceAfterDrop
                                    : SqlTemporaryTableLifecycleIssueType.ReferenceBeforeCreate,

                                StartOffset = item.StartOffset,

                                Message = wasDropped
                                    ? $"Temporary table '{item.TableName}' is referenced after being dropped."
                                    : $"Temporary table '{item.TableName}' is referenced before being created."
                            });
                        }

                        break;

                    case SqlTemporaryTableEventType.Drop:

                        if (isCreated)
                        {
                            states[item.TableName] = false;
                        }
                        else if (!item.IsIfExists)
                        {
                            issues.Add(new SqlTemporaryTableLifecycleIssue
                            {
                                TableName = item.TableName,
                                IssueType = SqlTemporaryTableLifecycleIssueType.DropBeforeCreate,
                                StartOffset = item.StartOffset,
                                Message = $"Temporary table '{item.TableName}' is dropped before being created."
                            });
                        }

                        break;
                }
            }

            return new SqlTemporaryTableLifecycleResult
            {
                Issues = issues
            };
        }
    }
}
