using System.Reflection;

namespace Gist.Api.Parity;

internal enum TestStatus
{
    Runnable,
    Skipped,
    NonRunnable,
}

internal sealed class TestDescriptor
{
    public string MethodId { get; init; } = string.Empty;

    public string DisplayName { get; init; } = string.Empty;

    public TestStatus Status { get; init; }

    public string Kind { get; init; } = string.Empty;

    public string Detail { get; init; } = string.Empty;

    public IReadOnlyList<string> Operations { get; init; } = [];

    public IReadOnlyList<string> Cases { get; init; } = [];
}

internal sealed class TestDiscoveryResult
{
    public List<TestDescriptor> Tests { get; } = [];

    public List<string> Errors { get; } = [];
}

internal static class TestDiscovery
{
    private const string FactAttributeName = "Xunit.FactAttribute";
    private const string TheoryAttributeName = "Xunit.TheoryAttribute";
    private const string TraitAttributeName = "Xunit.TraitAttribute";
    private const string DataAttributeName = "Xunit.Sdk.DataAttribute";

    public static TestDiscoveryResult Discover(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        var result = new TestDiscoveryResult();
        Type[] types;
        try
        {
            types = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            types = exception.Types.Where(type => type is not null).ToArray()!;
            foreach (Exception? loaderException in exception.LoaderExceptions.Where(item => item is not null))
            {
                result.Errors.Add($"test assembly type load error: {loaderException!.Message}");
            }
        }

        foreach (Type type in types.OrderBy(type => type.FullName, StringComparer.Ordinal))
        {
            if (!type.IsClass)
            {
                continue;
            }

            IList<CustomAttributeData> typeAttributes = type.GetCustomAttributesData();
            (List<string> classOperations, List<string> classCases, bool classHasParityTrait) =
                ExtractTraits(typeAttributes, $"type {type.FullName ?? type.Name}", result.Errors);
            bool hasFactOrTheoryMethod = false;
            foreach (MethodInfo method in type
                .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                .OrderBy(method => method.MetadataToken))
            {
                IList<CustomAttributeData> methodAttributes = method.GetCustomAttributesData();
                bool hasFactOrTheory = methodAttributes.Any(attribute => DerivesFrom(attribute.AttributeType, FactAttributeName));
                (List<string> methodOperations, List<string> methodCases, bool methodHasParityTrait) =
                    ExtractTraits(methodAttributes, $"method {type.FullName}.{method.Name}", result.Errors);
                if (!hasFactOrTheory && !methodHasParityTrait)
                {
                    continue;
                }

                if (hasFactOrTheory)
                {
                    hasFactOrTheoryMethod = true;
                }

                string methodId = BuildMethodId(type, method);
                string displayName = $"{type.FullName}.{method.Name}";
                if (!hasFactOrTheory)
                {
                    result.Tests.Add(new TestDescriptor
                    {
                        MethodId = methodId,
                        DisplayName = displayName,
                        Status = TestStatus.NonRunnable,
                        Kind = "Trait",
                        Detail = "trait on a method without a Fact or Theory attribute",
                        Operations = [.. methodOperations],
                        Cases = [.. methodCases],
                    });
                    continue;
                }

                bool isTheory = methodAttributes.Any(attribute => DerivesFrom(attribute.AttributeType, TheoryAttributeName));
                string kind = isTheory ? "Theory" : "Fact";
                (bool skipped, string skipReason) = GetSkip(methodAttributes);
                if (skipped)
                {
                    result.Tests.Add(new TestDescriptor
                    {
                        MethodId = methodId,
                        DisplayName = displayName,
                        Status = TestStatus.Skipped,
                        Kind = kind,
                        Detail = $"Skip = {skipReason}",
                        Operations = [.. classOperations, .. methodOperations],
                        Cases = [.. classCases, .. methodCases],
                    });
                    continue;
                }

                string? runnabilityProblem = RunnabilityProblem(type, method, isTheory, methodAttributes);
                if (runnabilityProblem is not null)
                {
                    result.Tests.Add(new TestDescriptor
                    {
                        MethodId = methodId,
                        DisplayName = displayName,
                        Status = TestStatus.NonRunnable,
                        Kind = kind,
                        Detail = runnabilityProblem,
                        Operations = [.. classOperations, .. methodOperations],
                        Cases = [.. classCases, .. methodCases],
                    });
                    continue;
                }

                result.Tests.Add(new TestDescriptor
                {
                    MethodId = methodId,
                    DisplayName = displayName,
                    Status = TestStatus.Runnable,
                    Kind = kind,
                    Operations = [.. classOperations, .. methodOperations],
                    Cases = [.. classCases, .. methodCases],
                });
            }

            if (classHasParityTrait && !hasFactOrTheoryMethod)
            {
                result.Tests.Add(new TestDescriptor
                {
                    MethodId = $"{type.FullName}::<type>",
                    DisplayName = $"{type.FullName}.<type>",
                    Status = TestStatus.NonRunnable,
                    Kind = "Trait",
                    Detail = "trait on a class without a Fact or Theory method",
                    Operations = [.. classOperations],
                    Cases = [.. classCases],
                });
            }
        }

        return result;
    }

    private static (List<string> Operations, List<string> Cases, bool HasParityTrait) ExtractTraits(
        IEnumerable<CustomAttributeData> attributes,
        string owner,
        List<string> errors)
    {
        var operations = new List<string>();
        var cases = new List<string>();
        bool hasParityTrait = false;
        foreach (CustomAttributeData attribute in attributes)
        {
            if (!DerivesFrom(attribute.AttributeType, TraitAttributeName))
            {
                continue;
            }

            if (attribute.ConstructorArguments.Count != 2
                || attribute.ConstructorArguments[0].Value is not string name
                || attribute.ConstructorArguments[1].Value is not string value)
            {
                errors.Add($"malformed Trait attribute on {owner}");
                continue;
            }

            if (name == "Operation")
            {
                hasParityTrait = true;
                if (string.IsNullOrWhiteSpace(value))
                {
                    errors.Add($"malformed Operation trait on {owner}: value must be non-blank");
                }
                else
                {
                    operations.Add(value);
                }
            }
            else if (name == "Case")
            {
                hasParityTrait = true;
                if (string.IsNullOrWhiteSpace(value))
                {
                    errors.Add($"malformed Case trait on {owner}: value must be non-blank");
                }
                else
                {
                    cases.Add(value);
                }
            }
        }

        return (operations, cases, hasParityTrait);
    }

    private static (bool Skipped, string Reason) GetSkip(IEnumerable<CustomAttributeData> attributes)
    {
        foreach (CustomAttributeData attribute in attributes)
        {
            if (!DerivesFrom(attribute.AttributeType, FactAttributeName))
            {
                continue;
            }

            foreach (CustomAttributeNamedArgument namedArgument in attribute.NamedArguments)
            {
                if (namedArgument.MemberName != "Skip" || namedArgument.TypedValue.Value is null)
                {
                    continue;
                }

                string reason = namedArgument.TypedValue.Value is string value
                    ? value.Length == 0 ? "(empty)" : value
                    : namedArgument.TypedValue.Value.ToString() ?? string.Empty;
                return (true, reason);
            }
        }

        return (false, string.Empty);
    }

    private static string? RunnabilityProblem(
        Type type,
        MethodInfo method,
        bool isTheory,
        IEnumerable<CustomAttributeData> methodAttributes)
    {
        if (!IsEffectivelyPublic(type))
        {
            return $"test class {type.FullName} is not public";
        }

        if (type.IsAbstract || type.IsInterface)
        {
            return $"test class {type.FullName} is abstract or an interface";
        }

        if (type.IsGenericTypeDefinition || type.ContainsGenericParameters)
        {
            return $"test class {type.FullName} is generic";
        }

        if (!method.IsPublic)
        {
            return $"test method {method.Name} is not public";
        }

        if (method.IsStatic)
        {
            return $"test method {method.Name} is static";
        }

        if (method.IsAbstract)
        {
            return $"test method {method.Name} is abstract";
        }

        if (method.IsGenericMethodDefinition || method.ContainsGenericParameters)
        {
            return $"test method {method.Name} is generic";
        }

        if (method.IsSpecialName)
        {
            return $"test method {method.Name} is a special-name method";
        }

        int parameterCount = method.GetParameters().Length;
        if (!isTheory && parameterCount > 0)
        {
            return "Fact method must not have parameters";
        }

        if (isTheory && !methodAttributes.Any(IsTheoryDataAttribute))
        {
            return "Theory method has no data attributes";
        }

        return null;
    }

    private static bool IsTheoryDataAttribute(CustomAttributeData attribute)
    {
        string? fullName = attribute.AttributeType.FullName;
        return fullName is "Xunit.InlineDataAttribute" or "Xunit.MemberDataAttribute" or "Xunit.ClassDataAttribute"
            || DerivesFrom(attribute.AttributeType, DataAttributeName);
    }

    private static bool IsEffectivelyPublic(Type type)
    {
        if (type.IsNested)
        {
            return type.IsNestedPublic && type.DeclaringType is not null && IsEffectivelyPublic(type.DeclaringType);
        }

        return type.IsPublic;
    }

    private static bool DerivesFrom(Type? type, string fullName)
    {
        while (type is not null)
        {
            if (string.Equals(type.FullName, fullName, StringComparison.Ordinal))
            {
                return true;
            }

            type = type.BaseType;
        }

        return false;
    }

    private static string BuildMethodId(Type type, MethodInfo method)
    {
        string parameters = string.Join(
            ",",
            method.GetParameters().Select(parameter => parameter.ParameterType.FullName ?? parameter.ParameterType.Name));
        return $"{type.FullName}::{method.Name}({parameters})";
    }
}

internal sealed class TestValidationResult
{
    public List<string> Errors { get; } = [];

    public Dictionary<string, List<string>> OperationTests { get; } = new(StringComparer.Ordinal);

    public Dictionary<string, List<string>> OperationCases { get; } = new(StringComparer.Ordinal);

    public Dictionary<string, List<string>> CaseTests { get; } = new(StringComparer.Ordinal);

    public int RunnableTests { get; set; }

    public int SkippedTests { get; set; }

    public int NonRunnableTests { get; set; }
}

internal static class TestValidator
{
    public static TestValidationResult Validate(ContractInventory inventory, TestDiscoveryResult discovery)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentNullException.ThrowIfNull(discovery);
        var result = new TestValidationResult();
        result.Errors.AddRange(discovery.Errors);
        var knownOperations = inventory.Operations.Select(operation => operation.Name).ToHashSet(StringComparer.Ordinal);
        var knownCases = inventory.Cases.ToHashSet(StringComparer.Ordinal);
        var operationMethods = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var operationCaseIds = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var caseMethods = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);

        foreach (TestDescriptor test in discovery.Tests.OrderBy(test => test.MethodId, StringComparer.Ordinal))
        {
            if (test.Status == TestStatus.Skipped)
            {
                result.SkippedTests++;
                result.Errors.Add($"skipped test is not allowed: {test.DisplayName} ({test.Detail})");
                continue;
            }

            if (test.Status != TestStatus.Runnable)
            {
                result.NonRunnableTests++;
                result.Errors.Add(
                    $"non-runnable trait mapping on {test.DisplayName}: {test.Detail}{FormatTraits(test)}");
                continue;
            }

            result.RunnableTests++;
            ReportDuplicates("Operation", test.Operations, test.DisplayName, result.Errors);
            ReportDuplicates("Case", test.Cases, test.DisplayName, result.Errors);

            foreach (string operationName in test.Operations)
            {
                if (!knownOperations.Contains(operationName))
                {
                    result.Errors.Add($"unknown Operation trait '{operationName}' on test method {test.DisplayName}");
                    continue;
                }

                if (!operationMethods.TryGetValue(operationName, out HashSet<string>? methods))
                {
                    methods = new HashSet<string>(StringComparer.Ordinal);
                    operationMethods[operationName] = methods;
                }

                methods.Add(test.DisplayName);
            }

            foreach (string caseId in test.Cases)
            {
                if (!knownCases.Contains(caseId))
                {
                    result.Errors.Add($"unknown Case trait '{caseId}' on test method {test.DisplayName}");
                    continue;
                }

                if (!caseMethods.TryGetValue(caseId, out Dictionary<string, string>? methods))
                {
                    methods = new Dictionary<string, string>(StringComparer.Ordinal);
                    caseMethods[caseId] = methods;
                }

                methods[test.MethodId] = test.DisplayName;
            }

            foreach (string operationName in test.Operations.Where(knownOperations.Contains).Distinct(StringComparer.Ordinal))
            {
                if (!operationCaseIds.TryGetValue(operationName, out HashSet<string>? caseIds))
                {
                    caseIds = new HashSet<string>(StringComparer.Ordinal);
                    operationCaseIds[operationName] = caseIds;
                }

                foreach (string caseId in test.Cases.Where(knownCases.Contains))
                {
                    caseIds.Add(caseId);
                }
            }
        }

        foreach (OperationSpec operation in inventory.Operations)
        {
            if (!operationMethods.TryGetValue(operation.Name, out HashSet<string>? methods) || methods.Count == 0)
            {
                result.Errors.Add($"untested operation: {operation.Name} (no runnable test method has Operation trait)");
                continue;
            }

            result.OperationTests[operation.Name] = [.. methods.OrderBy(name => name, StringComparer.Ordinal)];
            result.OperationCases[operation.Name] = operationCaseIds.TryGetValue(operation.Name, out HashSet<string>? caseIds)
                ? [.. caseIds.OrderBy(caseId => caseId, StringComparer.Ordinal)]
                : [];
        }

        foreach (string caseId in inventory.Cases)
        {
            if (!caseMethods.TryGetValue(caseId, out Dictionary<string, string>? methods) || methods.Count == 0)
            {
                result.Errors.Add($"missing case mapping: {caseId} (no runnable test method has Case trait)");
                continue;
            }

            if (methods.Count > 1)
            {
                result.Errors.Add(
                    $"duplicate case mapping: {caseId} mapped by distinct test methods: {string.Join(", ", methods.Values.OrderBy(name => name, StringComparer.Ordinal))}");
                continue;
            }

            result.CaseTests[caseId] = [methods.Values.Single()];
        }

        return result;
    }

    private static void ReportDuplicates(
        string traitName,
        IReadOnlyList<string> values,
        string displayName,
        List<string> errors)
    {
        foreach (string value in values.Distinct(StringComparer.Ordinal))
        {
            int count = values.Count(item => string.Equals(item, value, StringComparison.Ordinal));
            if (count > 1)
            {
                errors.Add($"duplicate {traitName} trait '{value}' on test method {displayName}");
            }
        }
    }

    private static string FormatTraits(TestDescriptor test)
    {
        var parts = new List<string>();
        if (test.Operations.Count > 0)
        {
            parts.Add($"Operation={string.Join(",", test.Operations)}");
        }

        if (test.Cases.Count > 0)
        {
            parts.Add($"Case={string.Join(",", test.Cases)}");
        }

        return parts.Count == 0 ? string.Empty : $" [{string.Join("; ", parts)}]";
    }
}
