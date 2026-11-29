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
    /// Sorts temporary tables based on their dependency relationships.
    /// </summary>

    /// <summary>
    /// Sorts temporary tables based on their dependency relationships
    /// and identifies tables involved in dependency cycles.
    /// </summary>
    public sealed class SqlTemporaryTableDependencySorter
    {
        /// <summary>
        /// Sorts temporary tables in dependency order.
        /// </summary>
        /// <param name="graph">The temporary table dependency graph.</param>
        /// <returns>The sorting result.</returns>
        public SqlTemporaryTableDependencySortResult Sort(
            SqlTemporaryTableDependencyGraph graph)
        {
            ArgumentNullException.ThrowIfNull(graph);

            var adjacency = new Dictionary<string, HashSet<string>>(
                StringComparer.OrdinalIgnoreCase);

            var inDegree = new Dictionary<string, int>(
                StringComparer.OrdinalIgnoreCase);

            foreach (var node in graph.Nodes)
            {
                if (adjacency.ContainsKey(node.TableName))
                    continue;

                adjacency[node.TableName] = new HashSet<string>(
                    StringComparer.OrdinalIgnoreCase);

                inDegree[node.TableName] = 0;
            }

            foreach (var dependency in graph.Dependencies)
            {
                var source = dependency.SourceTable;
                var dependent = dependency.DependentTable;

                if (!adjacency.ContainsKey(source) ||
                    !adjacency.ContainsKey(dependent))
                {
                    continue;
                }

                if (adjacency[source].Add(dependent))
                    inDegree[dependent]++;
            }

            var queue = new Queue<string>(
                inDegree
                    .Where(x => x.Value == 0)
                    .Select(x => x.Key));

            var orderedTables = new List<string>();

            while (queue.Count > 0)
            {
                var current = queue.Dequeue();

                orderedTables.Add(current);

                foreach (var dependent in adjacency[current])
                {
                    inDegree[dependent]--;

                    if (inDegree[dependent] == 0)
                        queue.Enqueue(dependent);
                }
            }

            var cyclicTables = FindCyclicTables(adjacency);

            return new SqlTemporaryTableDependencySortResult
            {
                OrderedTables = orderedTables,
                CyclicTables = cyclicTables
            };
        }

        /// <summary>
        /// Finds nodes that belong to actual dependency cycles
        /// using Tarjan's strongly connected components algorithm.
        /// </summary>
        /// <param name="adjacency">The graph adjacency list.</param>
        /// <returns>The names of tables involved in cycles.</returns>
        private static IReadOnlyList<string> FindCyclicTables(
            Dictionary<string, HashSet<string>> adjacency)
        {
            var index = 0;

            var indices = new Dictionary<string, int>(
                StringComparer.OrdinalIgnoreCase);

            var lowLinks = new Dictionary<string, int>(
                StringComparer.OrdinalIgnoreCase);

            var stack = new Stack<string>();

            var onStack = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);

            var cyclicTables = new List<string>();

            void StrongConnect(string node)
            {
                indices[node] = index;
                lowLinks[node] = index;
                index++;

                stack.Push(node);
                onStack.Add(node);

                foreach (var neighbor in adjacency[node])
                {
                    if (!indices.ContainsKey(neighbor))
                    {
                        StrongConnect(neighbor);

                        lowLinks[node] = Math.Min(
                            lowLinks[node],
                            lowLinks[neighbor]);
                    }
                    else if (onStack.Contains(neighbor))
                    {
                        lowLinks[node] = Math.Min(
                            lowLinks[node],
                            indices[neighbor]);
                    }
                }

                if (lowLinks[node] != indices[node])
                    return;

                var component = new List<string>();
                string current;

                do
                {
                    current = stack.Pop();
                    onStack.Remove(current);
                    component.Add(current);
                }
                while (!string.Equals(
                    current,
                    node,
                    StringComparison.OrdinalIgnoreCase));

                if (component.Count > 1)
                {
                    cyclicTables.AddRange(component);
                }
                else if (adjacency[node].Contains(node))
                {
                    cyclicTables.Add(node);
                }
            }

            foreach (var node in adjacency.Keys)
            {
                if (!indices.ContainsKey(node))
                    StrongConnect(node);
            }

            return cyclicTables;
        }
    }

}
