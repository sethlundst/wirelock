using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.Immutable;
using System.IO;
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
            context.RegisterSymbolAction(CheckType, SymbolKind.NamedType);
        }

        private static void CheckType(SymbolAnalysisContext context)
        {
            var type = (INamedTypeSymbol)context.Symbol;
            ImmutableHashSet<string> savedNames = ReadSavedNames(context);
            var namesInCode = new HashSet<string>();
            
            foreach (IPropertySymbol property in type.GetMembers().OfType<IPropertySymbol>())
            {
                if (property.DeclaredAccessibility != Accessibility.Public || property.IsStatic)
                {
                    continue;
                }
                
                var name = $"{type.Name}.{property.Name}";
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

            foreach (string savedName in savedNames)
            {
                if (savedName.StartsWith($"{type.Name}.", StringComparison.Ordinal)
                    && !namesInCode.Contains(savedName))
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        MissingRule,
                        type.Locations[0],
                        savedName
                    ));
                }
            }
        }

        private static ImmutableHashSet<string> ReadSavedNames(SymbolAnalysisContext context)
        {
            AdditionalText file = context.Options.AdditionalFiles
                .FirstOrDefault(f => Path.GetFileName(f.Path) == "Wirelock.txt");
            
            SourceText text = file?.GetText(context.CancellationToken);

            if (text == null)
            {
                return ImmutableHashSet<string>.Empty;
            }
            
            return text.Lines.Select(line => line.ToString().Trim()).ToImmutableHashSet();
        }

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics 
            => ImmutableArray.Create(NotSavedRule, MissingRule);
    }
}