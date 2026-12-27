using System.Linq;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Wirelock.Analyzers
{
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public class ContractAnalyzer : DiagnosticAnalyzer
    {
        private static readonly DiagnosticDescriptor Rule = new DiagnosticDescriptor(
            id: "WIRE001",
            title: "Found a property",
            messageFormat: "Found a property called '{0}'",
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

            foreach (var property in type.GetMembers().OfType<IPropertySymbol>())
            {
                if (property.DeclaredAccessibility != Accessibility.Public || property.IsStatic)
                {
                    continue;
                }
                
                var diagnostic = Diagnostic.Create(
                    Rule,
                    property.Locations[0],
                    $"{type.Name}.{property.Name}"
                );

                context.ReportDiagnostic(diagnostic);   
            }
        }

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics 
            => ImmutableArray.Create(Rule);
    }
}