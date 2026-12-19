using System;
using System.Collections.Generic;

namespace GenerateDynamicSql.Models.Join
{
    /// <summary>
    /// Describes an analyzed UPDATE or DELETE data-modification statement.
    /// </summary>
    public sealed class SqlDataModificationInfo
    {
        /// <summary>
        /// Gets the unique identifier of the query scope that represents this
        /// UPDATE or DELETE statement.
        /// </summary>
        public int ScopeId { get; init; }

        /// <summary>
        /// Gets the kind of data-modification statement.
        /// </summary>
        public SqlStatementKind StatementKind { get; init; }
            = SqlStatementKind.Unknown;

        /// <summary>
        /// Gets the target table name. When the target is written as an alias
        /// that resolves to a table in the FROM clause, this is the resolved
        /// base table name. For a table-variable target this is the variable
        /// name including its leading marker, for example <c>@t</c>.
        /// </summary>
        public string? TargetTableName { get; init; }

        /// <summary>
        /// Gets the target alias when one is present or resolved from the FROM
        /// clause.
        /// </summary>
        public string? TargetAlias { get; init; }

        /// <summary>
        /// Gets the kind of the data-modification target source. Named tables
        /// use <see cref="SqlTableSourceKind.NamedTable"/> and table variables
        /// use <see cref="SqlTableSourceKind.TableVariable"/> so consumers can
        /// distinguish them even when both expose a name.
        /// </summary>
        public SqlTableSourceKind TargetSourceKind { get; init; }
            = SqlTableSourceKind.Unknown;

        /// <summary>
        /// Gets the target identifiers exactly as written in the statement.
        /// For a table-variable target this is the variable name including its
        /// leading marker.
        /// </summary>
        public IReadOnlyList<string> TargetIdentifiers { get; init; }
            = Array.Empty<string>();

        /// <summary>
        /// Gets whether the target was written as an alias that was resolved to
        /// a table in the FROM clause.
        /// </summary>
        public bool IsTargetAliasResolved { get; init; }

        /// <summary>
        /// Gets whether the statement has a FROM clause.
        /// </summary>
        public bool HasFromClause { get; init; }

        /// <summary>
        /// Gets whether the statement has a WHERE clause.
        /// </summary>
        public bool HasWhereClause { get; init; }

        /// <summary>
        /// Gets whether the statement has a TOP row filter.
        /// </summary>
        public bool HasTopClause { get; init; }

        /// <summary>
        /// Gets whether the statement has SET clauses.
        /// </summary>
        public bool HasSetClause { get; init; }

        /// <summary>
        /// Gets the target columns of the SET clauses, in source order,
        /// formatted as dotted names. Assignment SET clauses contribute their
        /// assignment target column; function-call SET clauses (for example an
        /// XML <c>.modify()</c> call) contribute their call-target column when
        /// the target is a multi-part identifier.
        /// </summary>
        public IReadOnlyList<string> SetClauseColumns { get; init; }
            = Array.Empty<string>();

        /// <summary>
        /// Gets whether the statement contains any function-call SET clauses
        /// (for example <c>column.modify(...)</c>). These clauses have mutator
        /// syntax distinct from simple assignments and must be preserved
        /// conservatively by consumers.
        /// </summary>
        public bool HasFunctionCallSetClauses { get; init; }

        /// <summary>
        /// Gets whether a function-call SET clause target column could not be
        /// represented because ScriptDom supplied no multi-part call-target
        /// identifier (or no mutator function call). When true the statement
        /// was not fully analyzed.
        /// </summary>
        public bool HasUnresolvedSetClauseColumns { get; init; }

        /// <summary>
        /// Gets the number of JOINs analyzed in the statement's own FROM
        /// clause. JOINs inside subqueries and derived tables are included in
        /// the overall analysis result but are not counted here.
        /// </summary>
        public int FromJoinCount { get; init; }

        /// <summary>
        /// Gets whether any JOINs were analyzed in the statement's own FROM
        /// clause.
        /// </summary>
        public bool HasFromJoins => FromJoinCount > 0;
    }
}
