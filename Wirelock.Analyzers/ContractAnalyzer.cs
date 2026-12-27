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
        private static readonly DiagnosticDescriptor Rule = new DiagnosticDescriptor(
            id: "WIRE001",
            title: "Property not saved",
            messageFormat: "'{0}' isn't saved in Wirelock.txt",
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

            foreach (IPropertySymbol property in type.GetMembers().OfType<IPropertySymbol>())
            {
                if (property.DeclaredAccessibility != Accessibility.Public || property.IsStatic)
                {
                    continue;
                }
                
                var name = $"{type.Name}.{property.Name}";
                
                if (savedNames.Contains(name))
                {
                    continue;
                }
                
                var diagnostic = Diagnostic.Create(
                    Rule,
                    property.Locations[0],
                    name
                );

                context.ReportDiagnostic(diagnostic);   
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
            
            var result = text.Lines.Select(line => line.ToString().Trim()).ToImmutableHashSet();

            return result;
        }

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics 
            => ImmutableArray.Create(Rule);
    }
}