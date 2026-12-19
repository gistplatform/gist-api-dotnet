using System.Globalization;
using System.Reflection;
using System.Text;

namespace Gist.Api.Parity;

internal sealed class ApiMethod
{
    public string OperationName { get; init; } = string.Empty;

    public MethodInfo Method { get; init; } = null!;

    public string OwnerPath { get; init; } = string.Empty;

    public string Signature => ApiInspector.FormatSignature(Method, OwnerPath);
}

internal sealed class ApiInspection
{
    public IReadOnlyDictionary<string, List<ApiMethod>> Operations { get; init; } =
        new Dictionary<string, List<ApiMethod>>(StringComparer.Ordinal);

    public List<string> Errors { get; init; } = [];
}

internal static class ApiInspector
{
    public static ApiInspection Inspect(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        var operations = new Dictionary<string, List<ApiMethod>>(StringComparer.Ordinal);
        var errors = new List<string>();
        Type? clientType = assembly.GetType("Gist.Api.GistClient", throwOnError: false);
        if (clientType is null)
        {
            errors.Add("public API type Gist.Api.GistClient was not found");
            return new ApiInspection { Operations = operations, Errors = errors };
        }

        CollectMethods(clientType, "client", "GistClient", operations);
        foreach (PropertyInfo property in clientType
            .GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .OrderBy(property => property.Name, StringComparer.Ordinal))
        {
            if (!IsResourceType(assembly, property.PropertyType))
            {
                continue;
            }

            string prefix = ToSnakeCase(property.Name);
            string ownerPath = $"GistClient.{property.Name}";
            CollectResource(
                assembly,
                property.PropertyType,
                prefix,
                ownerPath,
                operations);
        }

        return new ApiInspection { Operations = operations, Errors = errors };
    }

    public static List<string> Validate(ContractInventory inventory, ApiInspection actual)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentNullException.ThrowIfNull(actual);
        var errors = new List<string>(actual.Errors);
        var knownOperations = new HashSet<string>(StringComparer.Ordinal);
        foreach (OperationSpec operation in inventory.Operations)
        {
            knownOperations.Add(operation.Name);
            if (!actual.Operations.TryGetValue(operation.Name, out List<ApiMethod>? methods) || methods.Count == 0)
            {
                errors.Add(
                    $"missing public method for operation {operation.Name}: expected {ExpectedMember(operation.Name)}");
                continue;
            }

            foreach (ApiMethod method in methods)
            {
                string? problem = ValidateMethod(method.Method, operation);
                if (problem is not null)
                {
                    errors.Add(
                        $"invalid public signature for operation {operation.Name}: {method.Signature} ({problem})");
                }
            }
        }

        foreach (string operationName in actual.Operations.Keys.OrderBy(name => name, StringComparer.Ordinal))
        {
            if (knownOperations.Contains(operationName))
            {
                continue;
            }

            List<ApiMethod> methods = actual.Operations[operationName];
            string signatures = methods.Count == 0
                ? "no public methods"
                : string.Join(" || ", methods.Select(method => method.Signature));
            errors.Add($"unknown public API operation {operationName}: {signatures}");
        }

        return errors;
    }

    public static string FormatSignature(MethodInfo method, string ownerPath)
    {
        ArgumentNullException.ThrowIfNull(method);
        string parameters = string.Join(", ", method.GetParameters().Select(FormatParameter));
        return $"public {FormatType(method.ReturnType)} {ownerPath}.{method.Name}({parameters})";
    }

    public static string ExpectedMember(string operationName)
    {
        string[] parts = operationName.Split('.');
        if (parts.Length < 2)
        {
            return operationName;
        }

        string methodName = $"{ToPascalCase(parts[^1])}Async";
        if (parts[0] == "client" && parts.Length == 2)
        {
            return $"GistClient.{methodName}";
        }

        if (parts[0] == "ecommerce" && parts.Length == 3)
        {
            return $"GistClient.Ecommerce.{ToPascalCase(parts[1])}.{methodName}";
        }

        if (parts.Length == 2)
        {
            return $"GistClient.{ToPascalCase(parts[0])}.{methodName}";
        }

        return $"GistClient.{string.Join('.', parts[..^1].Select(ToPascalCase))}.{methodName}";
    }

    private static void CollectResource(
        Assembly assembly,
        Type resourceType,
        string prefix,
        string ownerPath,
        Dictionary<string, List<ApiMethod>> operations)
    {
        CollectMethods(resourceType, prefix, ownerPath, operations);
        foreach (PropertyInfo property in resourceType
            .GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(property => IsResourceType(assembly, property.PropertyType))
            .OrderBy(property => property.Name, StringComparer.Ordinal))
        {
            string childPrefix = $"{prefix}.{ToSnakeCase(property.Name)}";
            string childOwnerPath = $"{ownerPath}.{property.Name}";
            CollectResource(assembly, property.PropertyType, childPrefix, childOwnerPath, operations);
        }
    }

    private static void CollectMethods(
        Type type,
        string prefix,
        string ownerPath,
        Dictionary<string, List<ApiMethod>> operations)
    {
        IEnumerable<MethodInfo> methods = type
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(method => method.Name.EndsWith("Async", StringComparison.Ordinal) && !method.IsSpecialName)
            .OrderBy(method => method.Name, StringComparer.Ordinal)
            .ThenBy(method => method.GetParameters().Length);
        foreach (MethodInfo method in methods)
        {
            string methodName = method.Name[..^"Async".Length];
            string operationName = $"{prefix}.{ToSnakeCase(methodName)}";
            if (!operations.TryGetValue(operationName, out List<ApiMethod>? group))
            {
                group = [];
                operations[operationName] = group;
            }

            group.Add(new ApiMethod { OperationName = operationName, Method = method, OwnerPath = ownerPath });
        }
    }

    private static bool IsResourceType(Assembly assembly, Type type)
        => type.Assembly == assembly
            && type.Namespace == "Gist.Api"
            && type.IsClass
            && type.Name.EndsWith("Resource", StringComparison.Ordinal);

    private static string? ValidateMethod(MethodInfo method, OperationSpec operation)
    {
        if (!method.IsPublic || method.IsStatic || method.IsAbstract)
        {
            return "method must be a public instance method";
        }

        if (!method.Name.EndsWith("Async", StringComparison.Ordinal))
        {
            return "method name must end with Async";
        }

        Type returnType = method.ReturnType;
        bool returnsTask = returnType == typeof(Task)
            || (returnType.IsGenericType && returnType.GetGenericTypeDefinition() == typeof(Task<>));
        if (!returnsTask)
        {
            return $"return type {FormatType(returnType)} must be Task or Task<T>";
        }

        ParameterInfo[] parameters = method.GetParameters();
        if (parameters.Length == 0 || parameters[^1].ParameterType != typeof(CancellationToken))
        {
            return "last parameter must be CancellationToken";
        }

        if (!parameters[^1].IsOptional)
        {
            return "trailing CancellationToken must be optional";
        }

        int requiredIds = operation.Name switch
        {
            "forms.find" or "tags.update" or "campaigns.subscribe" or "campaigns.unsubscribe" => 1,
            _ => operation.Path.Split('/').Count(segment => segment.StartsWith(':')),
        };
        if (parameters.TakeWhile(p => p.ParameterType == typeof(object) && !p.IsOptional).Count() < requiredIds)
        {
            return $"expected {requiredIds} required positional IDs before other parameters";
        }

        return null;
    }

    private static string FormatParameter(ParameterInfo parameter)
    {
        string type = FormatType(parameter.ParameterType);
        string name = parameter.Name ?? $"arg{parameter.Position}";
        if (parameter.ParameterType == typeof(CancellationToken))
        {
            return parameter.IsOptional ? $"{type} {name} = default" : $"{type} {name}";
        }

        if (parameter.HasDefaultValue)
        {
            if (parameter.DefaultValue is null)
            {
                return $"{type} {name} = null";
            }

            return $"{type} {name} = {Convert.ToString(parameter.DefaultValue, CultureInfo.InvariantCulture)}";
        }

        return parameter.IsOptional ? $"{type} {name} = default" : $"{type} {name}";
    }

    private static string FormatType(Type type)
    {
        Type? nullableUnderlying = Nullable.GetUnderlyingType(type);
        if (nullableUnderlying is not null)
        {
            return $"{FormatType(nullableUnderlying)}?";
        }

        if (type.IsArray)
        {
            return $"{FormatType(type.GetElementType()!)}[]";
        }

        if (type.IsGenericType)
        {
            string genericName = type.Name[..type.Name.IndexOf('`', StringComparison.Ordinal)];
            string arguments = string.Join(", ", type.GetGenericArguments().Select(FormatType));
            return $"{genericName}<{arguments}>";
        }

        string? alias = type.FullName switch
        {
            "System.Boolean" => "bool",
            "System.Byte" => "byte",
            "System.SByte" => "sbyte",
            "System.Char" => "char",
            "System.Decimal" => "decimal",
            "System.Double" => "double",
            "System.Single" => "float",
            "System.Int32" => "int",
            "System.UInt32" => "uint",
            "System.Int64" => "long",
            "System.UInt64" => "ulong",
            "System.Int16" => "short",
            "System.UInt16" => "ushort",
            "System.Object" => "object",
            "System.String" => "string",
            "System.Void" => "void",
            _ => null,
        };
        return alias ?? type.Name;
    }

    private static string ToSnakeCase(string name)
    {
        var builder = new StringBuilder(name.Length + 4);
        for (int index = 0; index < name.Length; index++)
        {
            char character = name[index];
            if (char.IsUpper(character))
            {
                bool boundary = index > 0
                    && (char.IsLower(name[index - 1])
                        || (index + 1 < name.Length && char.IsLower(name[index + 1])));
                if (boundary)
                {
                    builder.Append('_');
                }

                builder.Append(char.ToLowerInvariant(character));
            }
            else
            {
                builder.Append(character);
            }
        }

        return builder.ToString();
    }

    private static string ToPascalCase(string name)
    {
        var builder = new StringBuilder(name.Length);
        bool upperNext = true;
        foreach (char character in name)
        {
            if (character == '_')
            {
                upperNext = true;
                continue;
            }

            builder.Append(upperNext ? char.ToUpperInvariant(character) : character);
            upperNext = false;
        }

        return builder.ToString();
    }
}
