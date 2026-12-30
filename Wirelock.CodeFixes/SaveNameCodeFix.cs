using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.Text;

namespace Wirelock.CodeFixes
{
    [ExportCodeFixProvider(LanguageNames.CSharp), Shared]
    public class SaveNameCodeFix : CodeFixProvider
    {
        private const string Title = "Save name to Wirelock.txt";

        public override ImmutableArray<string> FixableDiagnosticIds 
            => ImmutableArray.Create("WIRE001", "WIRE003");

        public override FixAllProvider GetFixAllProvider()
            => new SaveAllNames();
        
        public override Task RegisterCodeFixesAsync(CodeFixContext context)
        {
            context.RegisterCodeFix(
                CodeAction.Create(
                    Title,
                    cancellationToken => SaveNames(context.Document.Project, context.Diagnostics, cancellationToken),
                    equivalenceKey: Title
                ),
                context.Diagnostics
            );

            return Task.CompletedTask;
        }

        private static async Task<Solution> SaveNames(
            Project project,
            ImmutableArray<Diagnostic> diagnostics,
            CancellationToken cancellationToken)
        {
            TextDocument file = project.AdditionalDocuments
                .First(document => document.Name == "Wirelock.txt");

            SourceText text = await file.GetTextAsync(cancellationToken);

            IEnumerable<string> names = text.Lines
                .Select(line => line.ToString().Trim())
                .Concat(diagnostics.SelectMany(diagnostic => diagnostic.Properties["Names"].Split('\n')))
                .Where(name => name != "")
                .Distinct()
                .OrderBy(name => name, StringComparer.Ordinal);

            SourceText newText = SourceText.From(string.Join("\n", names) + "\n", text.Encoding);

            return project.Solution.WithAdditionalDocumentText(file.Id, newText);
        }

        // Roslyn's built-in "fix all" only changes C# files, so this one updates Wirelock.txt
        private class SaveAllNames : FixAllProvider
        {
            public override IEnumerable<FixAllScope> GetSupportedFixAllScopes()
                => new[] { FixAllScope.Solution };

            public override Task<CodeAction> GetFixAsync(FixAllContext context)
                => Task.FromResult(CodeAction.Create(Title, _ => SaveAll(context), equivalenceKey: Title));

            private static async Task<Solution> SaveAll(FixAllContext context)
            {
                Solution solution = context.Solution;

                foreach (Project project in context.Solution.Projects)
                {
                    ImmutableArray<Diagnostic> diagnostics = await context.GetAllDiagnosticsAsync(project);

                    if (diagnostics.Any())
                    {
                        solution = await SaveNames(solution.GetProject(project.Id), diagnostics, context.CancellationToken);
                    }
                }

                return solution;
            }
        }
    }
}