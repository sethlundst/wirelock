using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;
using Wirelock.Analyzers;

namespace Wirelock.Tests;

public class ContractAnalyzerTests
{
    private static async Task RunTest(string code, string savedNames)
    {
        var test = new CSharpAnalyzerTest<ContractAnalyzer, DefaultVerifier>
        {
            TestCode = code,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net80.AddPackages([
                new PackageIdentity("Microsoft.AspNetCore.App.Ref", "8.0.0")])
        };

        test.TestState.AdditionalFiles.Add(("Wirelock.txt", savedNames));
        
        await test.RunAsync();
    }
    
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

    [Fact]
    public async Task PropertyRenamedButJsonNameKept_DoesNotReport()
    {
        await RunTest(
            code: """
                  using System.Text.Json.Serialization;

                  public record Order(int Id, [property: JsonPropertyName("Total")] decimal Amount);
                  """,
            savedNames: "Order.Id\nOrder.Total"
        );
    }
    
    [Fact]
    public async Task JsonNameChanged_ReportsMissingAndNotSaved()
    {
        await RunTest(
            code: """
                  using System.Text.Json.Serialization;

                  public record {|WIRE002:Order|}(int Id, [property: JsonPropertyName("price")] decimal {|WIRE001:Total|});
                  """,
            savedNames: "Order.Id\nOrder.Total"
        );
    }
    
    [Fact]
    public async Task JsonIgnoreAdded_ReportsMissing()
    {
        await RunTest(
            code: """
                  using System.Text.Json.Serialization;

                  public record {|WIRE002:Order|}(int Id, [property: JsonIgnore] decimal Total);
                  """,
            savedNames: "Order.Id\nOrder.Total"
        );
    }

    [Fact]
    public async Task JsonIgnoredOnlyWhenNull_DoesNotReport()
    {
        await RunTest(
            code: """
                  using System.Text.Json.Serialization;

                  public record Order(int Id, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Total);
                  """,
            savedNames: "Order.Id\nOrder.Total"
        );
    }
    
    [Fact]
    public async Task TypeNotInFile_DoesNotReport()
    {
        await RunTest(
            code: "public record Customer(int Id, string Name);",
            savedNames: "Order.Id\nOrder.Total"
        );
    }

    [Fact]
    public async Task PropertyAdded_ReportsNotSaved()
    {
        await RunTest(
            code: "public record Order(int Id, decimal Total, string {|WIRE001:Note|});",
            savedNames: "Order.Id\nOrder.Total"
        );
    }
    
    [Fact]
    public async Task JsonNameDiffersOnlyInCase_DoesNotReport()
    {
        await RunTest(
            code: """
                  using System.Text.Json.Serialization;

                  public record Order(int Id, [property: JsonPropertyName("total")] decimal Amount);
                  """,
            savedNames: "Order.Id\nOrder.Total"
        );
    }
    
    [Fact]
    public async Task PropertyInherited_DoesNotReport()
    {
        await RunTest(
            code: """
                  public record Entity(int Id);

                  public record Order(int Id, decimal Total) : Entity(Id);
                  """,
            savedNames: "Order.Id\nOrder.Total"
        );
    }

    [Fact]
    public async Task InheritedPropertyNotSaved_ReportsNotSaved()
    {
        await RunTest(
            code: """
                  public record Entity(int Id);

                  public record {|WIRE001:Order|}(int Id, decimal Total) : Entity(Id);
                  """,
            savedNames: "Order.Total"
        );
    }

    [Fact]
    public async Task OverriddenPropertyNotSaved_ReportsNotSavedOnce()
    {
        await RunTest(
            code: """
                  public abstract record Entity
                  {
                      public abstract int Id { get; }
                  }

                  public record Order(decimal Total) : Entity
                  {
                      public override int {|WIRE001:Id|} => 1;
                  }
                  """,
            savedNames: "Order.Total"
        );
    }
    
    [Theory]
    [InlineData("Customer")]
    [InlineData("Customer[]")]
    [InlineData("Task<ActionResult<List<Customer>>>")]
    public async Task EndpointReturnsUnsavedType_ReportsTypeNotSaved(string returnType)
    {
        await RunTest(
            code: $$"""
                    using System.Collections.Generic;
                    using System.Threading.Tasks;
                    using Microsoft.AspNetCore.Mvc;

                    public record Customer(int Id, string Name);

                    public abstract class CustomersController : ControllerBase
                    {
                        [HttpGet]
                        public abstract {{returnType}} {|WIRE003:Get|}();
                    }
                    """,
            savedNames: "Order.Id\nOrder.Total"
        );
    }

    [Fact]
    public async Task EndpointReturnsSavedType_DoesNotReport()
    {
        await RunTest(
            code: """
                  using Microsoft.AspNetCore.Mvc;

                  public record Order(int Id, decimal Total);

                  public abstract class OrdersController : ControllerBase
                  {
                      [HttpGet]
                      public abstract Order Get();
                  }
                  """,
            savedNames: "Order.Id\nOrder.Total"
        );
    }

    [Fact]
    public async Task MethodIsNotEndpoint_DoesNotReport()
    {
        await RunTest(
            code: """
                  public record Customer(int Id, string Name);

                  public abstract class CustomerService
                  {
                      public abstract Customer Get();
                  }
                  """,
            savedNames: "Order.Id\nOrder.Total"
        );
    }
}
