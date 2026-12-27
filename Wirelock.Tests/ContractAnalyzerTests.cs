using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;
using Wirelock.Analyzers;

namespace Wirelock.Tests;

public class ContractAnalyzerTests
{
    [Fact]
    public async Task PropertyRenamed_ReportsMissingAndNotSaved()
    {
        await RunTest(
            code: "public record {|WIRE002:Order|}(int Id, decimal {|WIRE001:Amount|});",
            savedNames: "Order.Id\nOrder.Total"
        );
    }

    [Fact]
    public async Task PropertyRemoved_ReportsMissing()
    {
        await RunTest(
            code: "public record {|WIRE002:Order|}(int Id);",
            savedNames: "Order.Id\nOrder.Total"
        );
    }
    
    [Fact]
    public async Task NothingChange_DoesNotReport()
    {
        await RunTest(
            code: "public record Order(int Id, decimal Total);",
            savedNames: "Order.Id\nOrder.Total"
        );
    }

    private static async Task RunTest(string code, string savedNames)
    {
        var test = new CSharpAnalyzerTest<ContractAnalyzer, DefaultVerifier>
        {
            TestCode = code,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net80
        };

        test.TestState.AdditionalFiles.Add(("Wirelock.txt", savedNames));
        
        await test.RunAsync();
    }
}
