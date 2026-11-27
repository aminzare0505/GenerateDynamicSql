using GenerateDynamicSql.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GenerateDynamicSql.Parsing;
/// <summary>
/// یکپارچه‌سازی و تطبیق پارامترها (Parameter Resolution).
/// </summary>
public sealed class SqlParameterResolver
{
    public SqlParameterResolutionResult Resolve(
        SqlVariableDiscoveryResult discovery,
        IReadOnlyList<SqlParameterDefinition> procedureParameters,
        IReadOnlyList<SqlParameterDefinition> additionalParameters)
    {
        ArgumentNullException.ThrowIfNull(discovery);
        ArgumentNullException.ThrowIfNull(procedureParameters);
        ArgumentNullException.ThrowIfNull(additionalParameters);

        var errors = new List<string>();

        var comparer = StringComparer.OrdinalIgnoreCase;

        var localNames = discovery.LocalVariables
            .Select(x => x.Name)
            .ToHashSet(comparer);

        var procedureNames = procedureParameters
            .Select(x => x.Name)
            .ToHashSet(comparer);

        var requiredExternalNames = discovery.ReferencedVariables
            .Where(name =>
                !localNames.Contains(name) &&
                !procedureNames.Contains(name))
            .ToHashSet(comparer);

        // Check duplicate additional definitions.
        var duplicateAdditionalNames = additionalParameters
            .GroupBy(x => x.Name, comparer)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key);

        foreach (var name in duplicateAdditionalNames)
            errors.Add($"Duplicate additional parameter definition: {name}");

        // Additional definitions must not duplicate SP parameters.
        foreach (var parameter in additionalParameters)
        {
            if (procedureNames.Contains(parameter.Name))
            {
                errors.Add(
                    $"Parameter {parameter.Name} is already defined in the stored procedure.");
            }
        }

        var additionalNames = additionalParameters
            .Select(x => x.Name)
            .ToHashSet(comparer);

        // Find missing definitions.
        foreach (var name in requiredExternalNames)
        {
            if (!additionalNames.Contains(name))
            {
                errors.Add(
                    $"No parameter definition was provided for {name}.");
            }
        }

        // Find unnecessary additional definitions.
        foreach (var name in additionalNames)
        {
            if (!requiredExternalNames.Contains(name))
            {
                errors.Add(
                    $"Additional parameter {name} is not referenced in the SQL script.");
            }
        }

        var resolvedParameters = procedureParameters
            .Concat(
                additionalParameters.Where(
                    x => requiredExternalNames.Contains(x.Name)))
            .ToList();

        return new SqlParameterResolutionResult
        {
            Parameters = resolvedParameters,
            Errors = errors
        };
    }
}