using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;
using Wirelock.Analyzers;

namespace Wirelock.Tests;

public class ContractAnalyzerTests
{
    private static async Task RunTest(string code, string savedNames, string? otherProject = null)
    {
        var test = new CSharpAnalyzerTest<ContractAnalyzer, DefaultVerifier>
        {
            TestCode = code,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net80.AddPackages([
                new PackageIdentity("Microsoft.AspNetCore.App.Ref", "8.0.0")])
        };

        test.TestState.AdditionalFiles.Add(("Wirelock.txt", savedNames));

        if (otherProject != null)
        {
            test.TestState.AdditionalReferences.Add(await BuildProject(otherProject));
        }

        await test.RunAsync();
    }

    // dotnet build gives the compiler other projects as DLLs, so this does the same
    private static async Task<MetadataReference> BuildProject(string code)
    {
        var project = CSharpCompilation.Create(
            "OtherProject",
            [CSharpSyntaxTree.ParseText(code)],
            await ReferenceAssemblies.Net.Net80.ResolveAsync(LanguageNames.CSharp, CancellationToken.None),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
        );

        using var dll = new MemoryStream();
        Assert.True(project.Emit(dll).Success);

        return MetadataReference.CreateFromImage(dll.ToArray());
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
    
    [Fact]
    public async Task UnsavedTypeFromAnotherProject_ReportsTypeNotSaved()
    {
        await RunTest(
            code: """
                  using Microsoft.AspNetCore.Mvc;

                  public abstract class SuppliersController : ControllerBase
                  {
                      [HttpGet]
                      public abstract Supplier {|WIRE003:Get|}();
                  }
                  """,
            savedNames: "Order.Id\nOrder.Total",
            otherProject: "public record Supplier(int Id, string Name);"
        );
    }

    [Fact]
    public async Task PropertyRemovedInAnotherProject_ReportsMissing()
    {
        await RunTest(
            code: """
                  using Microsoft.AspNetCore.Mvc;

                  public abstract class SuppliersController : ControllerBase
                  {
                      [HttpGet]
                      public abstract Supplier {|WIRE002:Get|}();
                  }
                  """,
            savedNames: "Supplier.Id\nSupplier.Name",
            otherProject: "public record Supplier(int Id);"
        );
    }
    
    [Theory]
    [InlineData("public string Note { set { } }")]
    [InlineData("public string Note { private get; set; }")]
    [InlineData("public string this[int index] => null;")]
    public async Task PropertyNotInJson_DoesNotReport(string property)
    {
        await RunTest(
            code: $$"""
                    public class Order
                    {
                        public int Id { get; set; }
                        {{property}}
                    }
                    """,
            savedNames: "Order.Id"
        );
    }
    
    [Fact]
    public async Task UnsavedTypeInsideSavedType_ReportsTypeNotSaved()
    {
        await RunTest(
            code: """
                  using System.Collections.Generic;
                  using Microsoft.AspNetCore.Mvc;

                  public record Item(string Name, int Quantity);

                  public record Order(int Id, List<Item> Items);

                  public abstract class OrdersController : ControllerBase
                  {
                      [HttpGet]
                      public abstract Order {|WIRE003:Get|}();
                  }
                  """,
            savedNames: "Order.Id\nOrder.Items"
        );
    }

    [Fact]
    public async Task TypeContainsItself_ReportsTypeNotSavedOnce()
    {
        await RunTest(
            code: """
                  using Microsoft.AspNetCore.Mvc;

                  public record Employee(int Id, Employee Manager);

                  public abstract class EmployeesController : ControllerBase
                  {
                      [HttpGet]
                      public abstract Employee {|WIRE003:Get|}();
                  }
                  """,
            savedNames: "Order.Id\nOrder.Total"
        );
    }

    [Fact]
    public async Task TypeOnlyInIgnoredProperty_DoesNotReport()
    {
        await RunTest(
            code: """
                  using System.Text.Json.Serialization;
                  using Microsoft.AspNetCore.Mvc;

                  public record Customer(int Id, string Name);

                  public record Order(int Id, [property: JsonIgnore] Customer Customer);

                  public abstract class OrdersController : ControllerBase
                  {
                      [HttpGet]
                      public abstract Order Get();
                  }
                  """,
            savedNames: "Order.Id"
        );
    }
    
    [Theory]
    [InlineData("IActionResult", "Ok(new Order(7, 99.5m))")]
    [InlineData("IActionResult", "BadRequest(new Order(7, 99.5m))")]
    [InlineData("IActionResult", "Json(new Order(7, 99.5m))")]
    [InlineData("IActionResult", "Ok(new { Order = new Order(7, 99.5m) })")]
    [InlineData("ActionResult<Order>", "Ok(new Order(7, 99.5m))")]
    public async Task EndpointPassesUnsavedTypeToResult_ReportsTypeNotSaved(string returnType, string result)
    {
        await RunTest(
            code: $$"""
                    using Microsoft.AspNetCore.Mvc;

                    public record Order(int Id, decimal Total);

                    public class OrdersController : Controller
                    {
                        [HttpGet]
                        public {{returnType}} {|WIRE003:Get|}() => {{result}};
                    }
                    """,
            savedNames: "Customer.Id\nCustomer.Name"
        );
    }
}
