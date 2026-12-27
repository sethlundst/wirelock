using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.Immutable;
using System.IO;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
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
                symbolContext => CheckType(symbolContext, savedNames),
                SymbolKind.NamedType
            );
        }

        private static void CheckType(SymbolAnalysisContext context, ImmutableHashSet<string> savedNames)
        {
            var type = (INamedTypeSymbol)context.Symbol;
           
            List<string> savedForType = savedNames
                .Where(name => name.StartsWith($"{type.Name}.", StringComparison.Ordinal))
                .ToList();

            if (savedForType.Count == 0)
            {
                return;
            }
            
            var namesInCode = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            
            foreach (IPropertySymbol property in type.GetMembers().OfType<IPropertySymbol>())
            {
                if (property.DeclaredAccessibility != Accessibility.Public || property.IsStatic || IsIgnored(property))
                {
                    continue;
                }
                
                var name = $"{type.Name}.{GetJsonName(property)}";
                namesInCode.Add(name);
                
                if (!savedNames.Contains(name))
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        NotSavedRule, 
                        property.Locations[0], 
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
                        type.Locations[0],
                        savedName
                    ));
                }
            }
        }
        
        private static string GetJsonName(IPropertySymbol property)
        {
            AttributeData attribute = FindAttribute(property, "JsonPropertyNameAttribute");

            return attribute?.ConstructorArguments.FirstOrDefault().Value as string ?? property.Name;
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
            => ImmutableArray.Create(NotSavedRule, MissingRule);
    }
}