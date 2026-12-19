namespace Gist.Api.Parity;

internal sealed class ParityResult
{
    public List<string> Errors { get; } = [];

    public List<string> ReportLines { get; } = [];

    public bool Success => Errors.Count == 0;
}

internal static class ParityChecker
{
    public static ParityResult Evaluate(
        ContractInventory inventory,
        ContractInventory? contract,
        ApiInspection api,
        TestDiscoveryResult testDiscovery)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentNullException.ThrowIfNull(api);
        ArgumentNullException.ThrowIfNull(testDiscovery);
        var result = new ParityResult();
        List<string> driftErrors = contract is null ? [] : DriftChecker.Compare(inventory, contract);
        List<string> apiErrors = ApiInspector.Validate(inventory, api);
        TestValidationResult testValidation = TestValidator.Validate(inventory, testDiscovery);
        result.Errors.AddRange(driftErrors);
        result.Errors.AddRange(apiErrors);
        result.Errors.AddRange(testValidation.Errors);

        int testedOperations = inventory.Operations.Count(operation => testValidation.OperationTests.ContainsKey(operation.Name));
        int mappedCases = inventory.Cases.Count(caseId => testValidation.CaseTests.ContainsKey(caseId));
        result.ReportLines.Add(
            $"parity inventory v{inventory.Version}: {inventory.Operations.Count} operations, {inventory.Cases.Count} cases");
        result.ReportLines.Add(
            contract is null
                ? "contract drift: not checked (standalone inventory)"
                : driftErrors.Count == 0
                    ? "contract drift: clean"
                    : $"contract drift: {driftErrors.Count} error(s)");
        result.ReportLines.Add(
            apiErrors.Count == 0
                ? $"public API: {inventory.Operations.Count}/{inventory.Operations.Count} operations matched"
                : $"public API: {apiErrors.Count} error(s)");
        result.ReportLines.Add(
            $"tests: {testValidation.RunnableTests} runnable Fact/Theory discovered; {testedOperations}/{inventory.Operations.Count} operations tested; {mappedCases}/{inventory.Cases.Count} cases mapped");

        foreach (OperationSpec operation in inventory.Operations)
        {
            bool hasApi = api.Operations.TryGetValue(operation.Name, out List<ApiMethod>? methods) && methods.Count > 0;
            bool hasTests = testValidation.OperationTests.TryGetValue(operation.Name, out List<string>? tests)
                && tests.Count > 0;
            string status = hasApi && hasTests ? "OK" : "FAIL";
            string signatures = hasApi
                ? string.Join(" || ", methods!.Select(method => method.Signature))
                : $"MISSING (expected {ApiInspector.ExpectedMember(operation.Name)})";
            string testEvidence = hasTests
                ? $"{tests!.Count} [{string.Join(", ", tests)}]"
                : "0 []";
            string cases = testValidation.OperationCases.TryGetValue(operation.Name, out List<string>? operationCases)
                && operationCases.Count > 0
                ? string.Join(", ", operationCases)
                : "none";
            result.ReportLines.Add(
                $"{status} {operation.Name} | api: {signatures} | tests: {testEvidence} | cases: [{cases}]");
        }

        return result;
    }
}
