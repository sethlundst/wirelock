using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;
using Wirelock.Analyzers;
using Wirelock.CodeFixes;

namespace Wirelock.Tests;

public class SaveNameCodeFixTests
{
    private static async Task RunTest(string code, string fixedCode, string savedNames, string fixedNames)
    {
        var test = new CSharpCodeFixTest<ContractAnalyzer, SaveNameCodeFix, DefaultVerifier>
        {
            TestCode = code,
            FixedCode = fixedCode,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net80.AddPackages([
                new PackageIdentity("Microsoft.AspNetCore.App.Ref", "8.0.0")]),
            // SaveNameCodeFix can only fix the whole solution at once
            CodeFixTestBehaviors = CodeFixTestBehaviors.SkipFixAllInDocumentCheck 
                                   | CodeFixTestBehaviors.SkipFixAllInProjectCheck
        };

        test.TestState.AdditionalFiles.Add(("Wirelock.txt", savedNames));
        test.FixedState.AdditionalFiles.Add(("Wirelock.txt", fixedNames));

        await test.RunAsync();
    }
    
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
    
    [Fact]
    public async Task TypeNotSaved_AddsItsNamesToFile()
    {
        const string code = """
                            using System.Text.Json.Serialization;
                            using Microsoft.AspNetCore.Mvc;

                            public record Customer(int Id, string Name, [property: JsonIgnore] string Notes);

                            public abstract class CustomersController : ControllerBase
                            {
                                [HttpGet]
                                public abstract Customer {|WIRE003:Get|}();
                            }
                            """;

        await RunTest(
            code: code,
            fixedCode: code.Replace("{|WIRE003:Get|}", "Get"),
            savedNames: "Order.Id",
            fixedNames: "Customer.Id\nCustomer.Name\nOrder.Id\n"
        );
    }
    
    [Theory]
    [InlineData("List<Order>")]
    [InlineData("Dictionary<string, Order>")]
    public async Task CustomListNotSaved_AddsItemNamesToFile(string baseType)
    {
        var code = $$"""
                     using System.Collections.Generic;
                     using Microsoft.AspNetCore.Mvc;

                     public record Order(int Id, decimal Total);

                     public class OrderList : {{baseType}} { }

                     public abstract class OrdersController : ControllerBase
                     {
                         [HttpGet]
                         public abstract OrderList {|WIRE003:Get|}();
                     }
                     """;

        await RunTest(
            code: code,
            fixedCode: code.Replace("{|WIRE003:Get|}", "Get"),
            savedNames: "Customer.Id",
            fixedNames: "Customer.Id\nOrder.Id\nOrder.Total\n"
        );
    }
}