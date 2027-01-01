using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.IO;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;

namespace Wirelock.Analyzers
{
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public class ContractAnalyzer : DiagnosticAnalyzer
    {
        private static readonly DiagnosticDescriptor NotSavedRule = new DiagnosticDescriptor(
            id: "WIRE001",
            title: "Property not saved",
            messageFormat: "'{0}' isn't saved in Wirelock.txt",
            category: "JSON",
            defaultSeverity: DiagnosticSeverity.Warning,
            isEnabledByDefault: true
        );
        
        private static readonly DiagnosticDescriptor MissingRule = new DiagnosticDescriptor(
            id: "WIRE002",
            title: "Saved property is missing",
            messageFormat: "'{0}' is saved in Wirelock.txt but missing from the code, so anything that reads it from your JSON could break",
            category: "JSON",
            defaultSeverity: DiagnosticSeverity.Warning,
            isEnabledByDefault: true
        );
        
        private static readonly DiagnosticDescriptor TypeNotSavedRule = new DiagnosticDescriptor(
            id: "WIRE003",
            title: "Type not saved",
            messageFormat: "'{0}' is returned by your API but isn't saved in Wirelock.txt",
            category: "JSON",
            defaultSeverity: DiagnosticSeverity.Warning,
            isEnabledByDefault: true
        );
        
        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterCompilationStartAction(OnCompilationStart);
        }

        private static void OnCompilationStart(CompilationStartAnalysisContext context)
        {
            ImmutableHashSet<string> savedNames =
                ReadSavedNames(context.Options, context.CancellationToken);
            
            context.RegisterSymbolAction(
                symbolContext => CheckType(
                    symbolContext,
                    (INamedTypeSymbol)symbolContext.Symbol,
                    savedNames
                ),
                SymbolKind.NamedType
            );

            context.RegisterSymbolStartAction(
                startContext => OnMethodStart(startContext, savedNames),
                SymbolKind.Method
            );
        }

        private static void CheckType(
            SymbolAnalysisContext context, 
            INamedTypeSymbol type, 
            ImmutableHashSet<string> savedNames)
        {
            List<string> savedForType = savedNames
                .Where(name => name.StartsWith($"{type.Name}.", StringComparison.Ordinal))
                .ToList();

            if (savedForType.Count == 0)
            {
                return;
            }
            
            var namesInCode = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            
            foreach (IPropertySymbol property in GetJsonProperties(type))
            {
                var name = $"{type.Name}.{GetJsonName(property)}";
                namesInCode.Add(name);

                if (!savedNames.Contains(name))
                {
                    // If the property is declared somewhere else, show the warning on this type or endpoint
                    Location location = SymbolEqualityComparer.Default.Equals(property.ContainingType, context.Symbol)
                        ? property.Locations[0]
                        : context.Symbol.Locations[0];
                    
                    context.ReportDiagnostic(Diagnostic.Create(
                        NotSavedRule,
                        location,
                        ImmutableDictionary<string, string>.Empty.Add("Names", name),
                        name
                    ));
                }
            }

            foreach (string savedName in savedForType)
            {
                if (!namesInCode.Contains(savedName))
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        MissingRule,
                        context.Symbol.Locations[0],
                        savedName
                    ));
                }
            }
        }
        
        // Collects the types an endpoint returns, then checks them at the end of the method
        private static void OnMethodStart(SymbolStartAnalysisContext context, ImmutableHashSet<string> savedNames)
        {
            var method = (IMethodSymbol)context.Symbol;

            if (!IsEndpoint(method))
            {
                return;
            }

            // Roslyn can call AddResultType from several threads at once, so this can't be a List
            var returnedTypes = new ConcurrentBag<ITypeSymbol> { method.ReturnType };

            context.RegisterOperationAction(
                operationContext => AddResultType((IArgumentOperation)operationContext.Operation, returnedTypes),
                OperationKind.Argument
            );

            context.RegisterSymbolEndAction(
                endContext => CheckEndpoint(endContext, returnedTypes, savedNames)
            );
        }

        // What ASP.NET Core calls the returned object in Ok(value), BadRequest(error) and Json(data)
        private static readonly string[] ResultParameters = { "value", "error", "data" };

        private static void AddResultType(IArgumentOperation argument, ConcurrentBag<ITypeSymbol> returnedTypes)
        {
            IParameterSymbol parameter = argument.Parameter;

            if (!ResultParameters.Contains(parameter?.Name)
                || parameter.ContainingNamespace.ToDisplayString() != "Microsoft.AspNetCore.Mvc")
            {
                return;
            }

            // Ok takes an object, so this finds the type before it was converted to one
            ITypeSymbol type = argument.Value is IConversionOperation conversion
                ? conversion.Operand.Type
                : argument.Value.Type;

            returnedTypes.Add(type);
        }

        private static void CheckEndpoint(
            SymbolAnalysisContext context,
            IEnumerable<ITypeSymbol> returnedTypes,
            ImmutableHashSet<string> savedNames)
        {
            // new { order.Id } makes a type with no name, so there's nothing to save it as
            IEnumerable<INamedTypeSymbol> types = returnedTypes
                .SelectMany(FindOwnTypes)
                .Where(type => !type.IsAnonymousType)
                .Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default);

            foreach (INamedTypeSymbol type in types)
            {
                if (!savedNames.Any(name => name.StartsWith($"{type.Name}.", StringComparison.Ordinal)))
                {
                    IEnumerable<string> names = GetJsonProperties(type)
                        .Select(property => $"{type.Name}.{GetJsonName(property)}");

                    context.ReportDiagnostic(Diagnostic.Create(
                        TypeNotSavedRule,
                        context.Symbol.Locations[0],
                        ImmutableDictionary<string, string>.Empty.Add("Names", string.Join("\n", names)),
                        type.Name
                    ));
                }
                else if (!SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, context.Symbol.ContainingAssembly))
                {
                    // Roslyn only gives CheckType the types in this project
                    CheckType(context, type, savedNames);
                }
            }
        }
        
        // [HttpGet], [HttpPost] et al. all inherit from HttpMethodAttribute
        private static bool IsEndpoint(IMethodSymbol method)
        {
            return method.GetAttributes().Any(a =>
                a.AttributeClass?.BaseType?.ToDisplayString() == "Microsoft.AspNetCore.Mvc.Routing.HttpMethodAttribute");
        }

        private static IEnumerable<INamedTypeSymbol> FindOwnTypes(ITypeSymbol returnType)
        {
            var ownTypes = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
            AddOwnTypes(returnType, ownTypes);

            // Lists and enums have no names to save
            return ownTypes.Where(type => GetJsonProperties(type).Any());
        }

        private static void AddOwnTypes(ITypeSymbol type, HashSet<INamedTypeSymbol> ownTypes)
        {
            if (type is IArrayTypeSymbol array)
            {
                AddOwnTypes(array.ElementType, ownTypes);
            }
            else if (type is INamedTypeSymbol namedType)
            {
                foreach (ITypeSymbol argument in namedType.TypeArguments)
                {
                    AddOwnTypes(argument, ownTypes);
                }

                // Add returns false for a type it already has, so a type that contains itself doesn't loop forever
                if (!IsFrameworkType(namedType) && ownTypes.Add(namedType.OriginalDefinition))
                {
                    // A type that inherits from List<Order> implements IEnumerable<Order>, so this finds Order
                    foreach (INamedTypeSymbol list in GetListInterfaces(namedType))
                    {
                        AddOwnTypes(list, ownTypes);
                    }

                    foreach (IPropertySymbol property in GetJsonProperties(namedType))
                    {
                        AddOwnTypes(property.Type, ownTypes);
                    }
                }
            }
        }

        // Every list and dictionary implements IEnumerable
        private static IEnumerable<INamedTypeSymbol> GetListInterfaces(INamedTypeSymbol type)
        {
            return type.AllInterfaces.Where(i => i.Name == "IEnumerable");
        }
        
        // Types that come with .NET, such as Task and List, are in System or Microsoft namespaces
        private static bool IsFrameworkType(INamedTypeSymbol type)
        {
            string firstPart = type.ContainingNamespace?.ToDisplayString().Split('.')[0];

            return firstPart == "System" || firstPart == "Microsoft";
        }
        
        private static string GetJsonName(IPropertySymbol property)
        {
            AttributeData attribute = FindAttribute(property, "JsonPropertyNameAttribute");

            return attribute?.ConstructorArguments.FirstOrDefault().Value as string ?? property.Name;
        }
        
        private static IEnumerable<IPropertySymbol> GetJsonProperties(INamedTypeSymbol type)
        {
            // The JSON for a list has its items, not its own properties such as Count
            if (GetListInterfaces(type).Any())
            {
                yield break;
            }

            var names = new HashSet<string>();

            for (INamedTypeSymbol current = type; current != null; current = current.BaseType)
            {
                foreach (IPropertySymbol property in current.GetMembers().OfType<IPropertySymbol>())
                {
                    // An overridden property is already in names, so the base one is skipped
                    if (property.GetMethod?.DeclaredAccessibility == Accessibility.Public
                        && !property.IsStatic
                        && !property.IsIndexer
                        && names.Add(property.Name)
                        && !IsIgnored(property))
                    {
                        yield return property;
                    }
                }
            }
        }
        
        private static bool IsIgnored(IPropertySymbol property)
        {
            AttributeData attribute = FindAttribute(property, "JsonIgnoreAttribute");

            if (attribute == null)
            {
                return false;
            }

            object condition = attribute
                .NamedArguments
                .FirstOrDefault(a => a.Key == "Condition").Value.Value;

            // 1 is JsonIgnoreCondition.Always
            return condition == null || (int)condition == 1;
        }

        private static AttributeData FindAttribute(IPropertySymbol property, string name)
        {
            return property.GetAttributes().FirstOrDefault(a =>
                a.AttributeClass?.ToDisplayString() == $"System.Text.Json.Serialization.{name}");
        }
        
        private static ImmutableHashSet<string> ReadSavedNames(AnalyzerOptions options, CancellationToken cancellationToken)
        {
            AdditionalText file = options.AdditionalFiles
                .FirstOrDefault(f => Path.GetFileName(f.Path) == "Wirelock.txt");

            SourceText text = file?.GetText(cancellationToken);

            return text == null
                ? ImmutableHashSet<string>.Empty
                : text.Lines
                    .Select(line => line.ToString().Trim())
                    .ToImmutableHashSet(StringComparer.OrdinalIgnoreCase);
        }

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics 
            => ImmutableArray.Create(NotSavedRule, MissingRule, TypeNotSavedRule);
    }
}