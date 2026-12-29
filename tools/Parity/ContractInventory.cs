using System.Text.Json;
using System.Text.RegularExpressions;

namespace Gist.Api.Parity;

internal sealed record OperationSpec(string Name, string Verb, string Path);

internal sealed record CaseRange(string Prefix, int Start, int End)
{
    public int Count => End - Start + 1;

    public bool Contains(string prefix, int number)
        => string.Equals(Prefix, prefix, StringComparison.Ordinal) && number >= Start && number <= End;
}

internal sealed class ContractInventory
{
    public const int CurrentVersion = 1;
    public const int ExpectedOperations = 189;
    public const int ExpectedCases = 560;
    public const int ExpectedCoreCases = 132;
    public const int ExpectedResourceCases = 428;

    public static IReadOnlyList<CaseRange> ExpectedCaseRanges { get; } =
    [
        new CaseRange("CORE", 1, ExpectedCoreCases),
        new CaseRange("RES", 1, ExpectedResourceCases),
    ];

    public int Version { get; init; } = CurrentVersion;

    public IReadOnlyList<OperationSpec> Operations { get; init; } = [];

    public IReadOnlyList<string> Cases { get; init; } = [];
}

internal static class ContractParser
{
    private static readonly Regex OperationNamePattern = new(
        @"^[a-z][a-z0-9_]*(\.[a-z0-9_]+)+$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex CaseIdPattern = new(
        @"^(CORE|RES)-\d{3}$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly HashSet<string> AllowedVerbs = new(StringComparer.Ordinal)
    {
        "GET",
        "POST",
        "PATCH",
        "DELETE",
    };

    public static ContractInventory Parse(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        string[] lines = markdown.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        int operationHeading = FindHeading(lines, "## Operation inventory");
        int caseHeading = FindHeading(lines, "## Named behavioural cases");
        if (operationHeading >= caseHeading)
        {
            throw new FormatException("contract operation inventory must appear before named behavioural cases");
        }

        List<OperationSpec> operations = ParseOperations(lines, operationHeading + 1, caseHeading);
        List<string> cases = ParseCases(lines, caseHeading + 1);
        return new ContractInventory { Version = ContractInventory.CurrentVersion, Operations = operations, Cases = cases };
    }

    internal static bool IsValidOperationName(string value) => OperationNamePattern.IsMatch(value);

    internal static bool IsValidCaseId(string value) => CaseIdPattern.IsMatch(value);

    internal static bool IsAllowedVerb(string value) => AllowedVerbs.Contains(value);

    private static int FindHeading(string[] lines, string heading)
    {
        int index = -1;
        for (int i = 0; i < lines.Length; i++)
        {
            if (string.Equals(lines[i].Trim(), heading, StringComparison.Ordinal))
            {
                if (index >= 0)
                {
                    throw new FormatException($"contract contains duplicate section heading '{heading}'");
                }

                index = i;
            }
        }

        if (index < 0)
        {
            throw new FormatException($"contract is missing section heading '{heading}'");
        }

        return index;
    }

    private static List<OperationSpec> ParseOperations(string[] lines, int start, int end)
    {
        var operations = new List<OperationSpec>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        bool headerSeen = false;
        bool separatorSeen = false;

        for (int i = start; i < end; i++)
        {
            string trimmed = lines[i].Trim();
            if (!trimmed.StartsWith('|'))
            {
                continue;
            }

            List<string> cells = SplitTableRow(trimmed, i + 1, 10);
            if (!headerSeen)
            {
                if (cells[0] != "Operation" || cells[1] != "Verb" || cells[2] != "Path")
                {
                    throw new FormatException($"contract line {i + 1}: malformed operation inventory header");
                }

                headerSeen = true;
                continue;
            }

            if (!separatorSeen)
            {
                if (!cells.All(IsSeparatorCell))
                {
                    throw new FormatException($"contract line {i + 1}: malformed operation inventory separator");
                }

                separatorSeen = true;
                continue;
            }

            string name = cells[0];
            string verb = cells[1];
            string path = cells[2];
            if (!IsValidOperationName(name))
            {
                throw new FormatException($"contract line {i + 1}: invalid operation name '{name}'");
            }

            if (!IsAllowedVerb(verb))
            {
                throw new FormatException($"contract line {i + 1}: invalid HTTP verb '{verb}' for operation {name}");
            }

            if (!IsValidPath(path))
            {
                throw new FormatException($"contract line {i + 1}: invalid path '{path}' for operation {name}");
            }

            if (!seen.Add(name))
            {
                throw new FormatException($"contract line {i + 1}: duplicate operation '{name}'");
            }

            operations.Add(new OperationSpec(name, verb, path));
        }

        if (!headerSeen || !separatorSeen)
        {
            throw new FormatException("contract operation inventory table is missing its header or separator");
        }

        if (operations.Count == 0)
        {
            throw new FormatException("contract operation inventory table has no rows");
        }

        return operations;
    }

    private static List<string> ParseCases(string[] lines, int start)
    {
        var cases = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        bool headerSeen = false;
        bool separatorSeen = false;

        for (int i = start; i < lines.Length; i++)
        {
            string trimmed = lines[i].Trim();
            if (!trimmed.StartsWith('|'))
            {
                continue;
            }

            if (IsTableHeaderRow(lines, i) && !trimmed.StartsWith("| Case ID |", StringComparison.Ordinal))
            {
                RejectCaseRowsAfterCaseTable(lines, i);
                break;
            }

            List<string> cells = SplitTableRow(trimmed, i + 1, 5);
            if (cells[0] == "Case ID")
            {
                if (cells[1] != "Ruby example" || cells[2] != "Behaviour")
                {
                    throw new FormatException($"contract line {i + 1}: malformed named case table header");
                }

                headerSeen = true;
                separatorSeen = false;
                continue;
            }

            if (!headerSeen)
            {
                throw new FormatException($"contract line {i + 1}: malformed named case table row before header");
            }

            if (!separatorSeen)
            {
                if (!cells.All(IsSeparatorCell))
                {
                    throw new FormatException($"contract line {i + 1}: malformed named case table separator");
                }

                separatorSeen = true;
                continue;
            }

            string caseId = cells[0];
            if (!IsValidCaseId(caseId))
            {
                throw new FormatException($"contract line {i + 1}: invalid case ID '{caseId}'");
            }

            if (!seen.Add(caseId))
            {
                throw new FormatException($"contract line {i + 1}: duplicate case ID '{caseId}'");
            }

            cases.Add(caseId);
        }

        if (!headerSeen || !separatorSeen)
        {
            throw new FormatException("contract named case table is missing its header or separator");
        }

        if (cases.Count == 0)
        {
            throw new FormatException("contract named case table has no rows");
        }

        return cases;
    }

    private static void RejectCaseRowsAfterCaseTable(string[] lines, int start)
    {
        for (int i = start; i < lines.Length; i++)
        {
            string trimmed = lines[i].Trim();
            if (!trimmed.StartsWith('|'))
            {
                continue;
            }

            int cellEnd = trimmed.IndexOf('|', 1);
            string firstCell = (cellEnd < 0 ? trimmed[1..] : trimmed[1..cellEnd]).Trim();
            if (firstCell.StartsWith("CORE-", StringComparison.Ordinal)
                || firstCell.StartsWith("RES-", StringComparison.Ordinal))
            {
                throw new FormatException(
                    $"contract line {i + 1}: named case row '{firstCell}' appears outside the named case table");
            }
        }
    }

    private static List<string> SplitTableRow(string trimmed, int lineNumber, int expectedColumns)
    {
        if (trimmed.Length < 2 || !trimmed.EndsWith('|'))
        {
            throw new FormatException($"contract line {lineNumber}: malformed table row");
        }

        string[] cells = trimmed[1..^1].Split('|').Select(cell => cell.Trim()).ToArray();
        if (cells.Length != expectedColumns)
        {
            throw new FormatException(
                $"contract line {lineNumber}: expected {expectedColumns} columns, found {cells.Length}");
        }

        return [.. cells];
    }

    private static bool IsTableHeaderRow(string[] lines, int index)
        => index + 1 < lines.Length
            && IsTableRow(lines[index + 1].Trim())
            && SplitRawCells(lines[index + 1].Trim()).All(IsSeparatorCell);

    private static bool IsTableRow(string trimmed)
        => trimmed.Length >= 2 && trimmed.StartsWith('|') && trimmed.EndsWith('|');

    private static string[] SplitRawCells(string trimmed)
        => trimmed[1..^1].Split('|').Select(cell => cell.Trim()).ToArray();

    private static bool IsSeparatorCell(string cell)
        => cell.Length >= 3 && cell.All(character => character is '-' or ':');

    private static bool IsValidPath(string path)
        => path.StartsWith('/') && path.Length > 1 && !path.Any(char.IsWhiteSpace);
}

internal static class InventoryParser
{
    public static ContractInventory Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new FormatException("malformed inventory: content is empty");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException exception)
        {
            throw new FormatException($"malformed inventory JSON: {exception.Message}", exception);
        }

        using (document)
        {
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new FormatException("malformed inventory: root must be a JSON object");
            }

            var rootProperties = ReadProperties(root, "inventory root", ["version", "operations", "cases"]);
            int version = ReadInt(rootProperties["version"], "inventory version");
            if (version != ContractInventory.CurrentVersion)
            {
                throw new FormatException(
                    $"malformed inventory: unsupported version {version}, expected {ContractInventory.CurrentVersion}");
            }

            List<OperationSpec> operations = ParseOperations(rootProperties["operations"]);
            List<string> cases = ParseCases(rootProperties["cases"]);
            return new ContractInventory { Version = version, Operations = operations, Cases = cases };
        }
    }

    private static Dictionary<string, JsonElement> ReadProperties(
        JsonElement element,
        string description,
        IReadOnlyCollection<string> expectedNames)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new FormatException($"malformed inventory: {description} must be an object");
        }

        var properties = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (JsonProperty property in element.EnumerateObject())
        {
            if (!expectedNames.Contains(property.Name))
            {
                throw new FormatException($"malformed inventory: unknown property '{property.Name}' on {description}");
            }

            if (!properties.TryAdd(property.Name, property.Value))
            {
                throw new FormatException($"malformed inventory: duplicate property '{property.Name}' on {description}");
            }
        }

        foreach (string expectedName in expectedNames)
        {
            if (!properties.ContainsKey(expectedName))
            {
                throw new FormatException($"malformed inventory: missing property '{expectedName}' on {description}");
            }
        }

        return properties;
    }

    private static int ReadInt(JsonElement element, string description)
    {
        if (element.ValueKind != JsonValueKind.Number || !element.TryGetInt32(out int value))
        {
            throw new FormatException($"malformed inventory: {description} must be an integer");
        }

        return value;
    }

    private static List<OperationSpec> ParseOperations(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Array)
        {
            throw new FormatException("malformed inventory: operations must be an array");
        }

        var operations = new List<OperationSpec>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        int index = 0;
        foreach (JsonElement item in element.EnumerateArray())
        {
            index++;
            string description = $"operation at index {index - 1}";
            var properties = ReadProperties(item, description, ["name", "verb", "path"]);
            string name = ReadString(properties["name"], $"{description} name");
            string verb = ReadString(properties["verb"], $"{description} verb");
            string path = ReadString(properties["path"], $"{description} path");
            if (!ContractParser.IsValidOperationName(name))
            {
                throw new FormatException($"malformed inventory: invalid operation name '{name}' at index {index - 1}");
            }

            if (!ContractParser.IsAllowedVerb(verb))
            {
                throw new FormatException($"malformed inventory: invalid verb '{verb}' for operation '{name}'");
            }

            if (!path.StartsWith('/') || path.Length <= 1 || path.Any(char.IsWhiteSpace))
            {
                throw new FormatException($"malformed inventory: invalid path '{path}' for operation '{name}'");
            }

            if (!seen.Add(name))
            {
                throw new FormatException($"malformed inventory: duplicate operation '{name}'");
            }

            operations.Add(new OperationSpec(name, verb, path));
        }

        if (operations.Count != ContractInventory.ExpectedOperations)
        {
            throw new FormatException(
                $"malformed inventory: expected {ContractInventory.ExpectedOperations} operations, found {operations.Count}");
        }

        return operations;
    }

    private static List<string> ParseCases(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Array)
        {
            throw new FormatException("malformed inventory: cases must be an array");
        }

        var cases = new List<string>();
        int index = 0;
        foreach (JsonElement item in element.EnumerateArray())
        {
            string caseId = ReadString(item, $"case at index {index}");
            index++;
            if (!ContractParser.IsValidCaseId(caseId))
            {
                throw new FormatException($"malformed inventory: invalid case ID '{caseId}'");
            }

            cases.Add(caseId);
        }

        ValidateCaseCoverage(
            cases,
            ContractInventory.ExpectedCaseRanges,
            ContractInventory.ExpectedCoreCases,
            ContractInventory.ExpectedResourceCases);
        return cases;
    }

    internal static void ValidateCaseCoverage(
        IReadOnlyList<string> cases,
        IReadOnlyList<CaseRange> expectedRanges,
        int expectedCoreCases,
        int expectedResourceCases)
    {
        int expectedTotal = expectedCoreCases + expectedResourceCases;
        int rangeTotal = expectedRanges.Sum(range => range.Count);
        if (rangeTotal != expectedTotal)
        {
            throw new FormatException(
                $"malformed inventory: expected case ranges cover {rangeTotal} cases, expected {expectedTotal}");
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        int coreCount = 0;
        int resourceCount = 0;
        foreach (string caseId in cases)
        {
            if (!ContractParser.IsValidCaseId(caseId))
            {
                throw new FormatException($"malformed inventory: invalid case ID '{caseId}'");
            }

            if (!seen.Add(caseId))
            {
                throw new FormatException($"malformed inventory: duplicate case ID '{caseId}'");
            }

            (string prefix, int number) = ParseCaseId(caseId);
            if (!expectedRanges.Any(range => range.Contains(prefix, number)))
            {
                throw new FormatException($"malformed inventory: case ID '{caseId}' is out of range");
            }

            if (prefix == "CORE")
            {
                coreCount++;
            }
            else
            {
                resourceCount++;
            }
        }

        if (cases.Count != expectedTotal)
        {
            throw new FormatException(
                $"malformed inventory: expected {expectedTotal} cases, found {cases.Count}");
        }

        if (coreCount != expectedCoreCases || resourceCount != expectedResourceCases)
        {
            throw new FormatException(
                $"malformed inventory: expected {expectedCoreCases} CORE and {expectedResourceCases} RES cases, found {coreCount} CORE and {resourceCount} RES");
        }
    }

    private static string ReadString(JsonElement element, string description)
    {
        if (element.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(element.GetString()))
        {
            throw new FormatException($"malformed inventory: {description} must be a non-empty string");
        }

        return element.GetString()!;
    }

    private static (string Prefix, int Number) ParseCaseId(string caseId)
    {
        int dash = caseId.IndexOf('-', StringComparison.Ordinal);
        return (caseId[..dash], int.Parse(caseId[(dash + 1)..], System.Globalization.CultureInfo.InvariantCulture));
    }
}

internal static class DriftChecker
{
    public static List<string> Compare(ContractInventory inventory, ContractInventory contract)
    {
        var errors = new List<string>();
        if (inventory.Operations.Count != contract.Operations.Count)
        {
            errors.Add(
                $"operation count drift: inventory={inventory.Operations.Count} contract={contract.Operations.Count}");
        }

        if (inventory.Cases.Count != contract.Cases.Count)
        {
            errors.Add($"case count drift: inventory={inventory.Cases.Count} contract={contract.Cases.Count}");
        }

        var inventoryOperations = inventory.Operations.ToDictionary(operation => operation.Name, StringComparer.Ordinal);
        var contractOperations = contract.Operations.ToDictionary(operation => operation.Name, StringComparer.Ordinal);
        foreach (OperationSpec operation in inventory.Operations)
        {
            if (!contractOperations.ContainsKey(operation.Name))
            {
                errors.Add($"operation missing from contract: {operation.Name} ({operation.Verb} {operation.Path})");
            }
        }

        foreach (OperationSpec operation in contract.Operations)
        {
            if (!inventoryOperations.ContainsKey(operation.Name))
            {
                errors.Add($"operation added in contract: {operation.Name} ({operation.Verb} {operation.Path})");
            }
        }

        foreach (OperationSpec operation in inventory.Operations)
        {
            if (contractOperations.TryGetValue(operation.Name, out OperationSpec? contractOperation)
                && (contractOperation.Verb != operation.Verb || contractOperation.Path != operation.Path))
            {
                errors.Add(
                    $"operation changed: {operation.Name} inventory={operation.Verb} {operation.Path} contract={contractOperation.Verb} {contractOperation.Path}");
            }
        }

        if (inventoryOperations.Count == contractOperations.Count
            && inventoryOperations.Keys.All(contractOperations.ContainsKey))
        {
            for (int index = 0; index < inventory.Operations.Count; index++)
            {
                if (inventory.Operations[index].Name != contract.Operations[index].Name)
                {
                    errors.Add(
                        $"operation order drift at index {index}: inventory='{inventory.Operations[index].Name}' contract='{contract.Operations[index].Name}'");
                    break;
                }
            }
        }

        var inventoryCases = inventory.Cases.ToHashSet(StringComparer.Ordinal);
        var contractCases = contract.Cases.ToHashSet(StringComparer.Ordinal);
        foreach (string caseId in inventory.Cases)
        {
            if (!contractCases.Contains(caseId))
            {
                errors.Add($"case missing from contract: {caseId}");
            }
        }

        foreach (string caseId in contract.Cases)
        {
            if (!inventoryCases.Contains(caseId))
            {
                errors.Add($"case added in contract: {caseId}");
            }
        }

        if (inventoryCases.SetEquals(contractCases))
        {
            for (int index = 0; index < inventory.Cases.Count; index++)
            {
                if (inventory.Cases[index] != contract.Cases[index])
                {
                    errors.Add(
                        $"case order drift at index {index}: inventory='{inventory.Cases[index]}' contract='{contract.Cases[index]}'");
                    break;
                }
            }
        }

        return errors;
    }
}
