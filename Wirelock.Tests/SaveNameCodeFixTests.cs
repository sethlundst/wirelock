using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;
using Wirelock.Analyzers;
using Wirelock.CodeFixes;

namespace Wirelock.Tests;

public class SaveNameCodeFixTests
{
    [Fact]
    public async Task PropertiesNotSaved_AddsThemToFile()
    {
        await RunTest(
            code: "public record Order(int Id, decimal {|WIRE001:Total|}, string {|WIRE001:Note|});",
            fixedCode: "public record Order(int Id, decimal Total, string Note);",
            savedNames: "Order.Id",
            fixedNames: "Order.Id\nOrder.Note\nOrder.Total\n"
        );
    }

    [Fact]
    public async Task PropertyRenamed_KeepsOldName()
    {
        await RunTest(
            code: "public record {|WIRE002:Order|}(int Id, decimal {|WIRE001:Amount|});",
            fixedCode: "public record {|WIRE002:Order|}(int Id, decimal Amount);",
            savedNames: "Order.Id\nOrder.Total",
            fixedNames: "Order.Amount\nOrder.Id\nOrder.Total\n"
        );
    }

    private static async Task RunTest(string code, string fixedCode, string savedNames, string fixedNames)
    {
        var test = new CSharpCodeFixTest<ContractAnalyzer, SaveNameCodeFix, DefaultVerifier>
        {
            TestCode = code,
            FixedCode = fixedCode,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net80,

            // SaveNameCodeFix can only fix the whole solution at once
            CodeFixTestBehaviors = CodeFixTestBehaviors.SkipFixAllInDocumentCheck 
                                   | CodeFixTestBehaviors.SkipFixAllInProjectCheck
        };

        test.TestState.AdditionalFiles.Add(("Wirelock.txt", savedNames));
        test.FixedState.AdditionalFiles.Add(("Wirelock.txt", fixedNames));

        await test.RunAsync();
    }
}