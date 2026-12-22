using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace DeSwitcher.Compiler
{
    internal static class Polyfills
    {
        private const string Space = "System.Runtime.CompilerServices";

        private static readonly Dictionary<string, string> Sources = new Dictionary<string, string>
        {
            [Space + ".IsExternalInit"] = "internal static class IsExternalInit { }",
            [Space + ".RequiredMemberAttribute"] = "internal sealed class RequiredMemberAttribute : System.Attribute { }",
            [Space + ".CompilerFeatureRequiredAttribute"] = "internal sealed class CompilerFeatureRequiredAttribute : System.Attribute { public CompilerFeatureRequiredAttribute(string featureName) { } }",
            [Space + ".CallerArgumentExpressionAttribute"] = "[System.AttributeUsage(System.AttributeTargets.Parameter)] internal sealed class CallerArgumentExpressionAttribute : System.Attribute { public CallerArgumentExpressionAttribute(string parameterName) { } }",
            ["System.Diagnostics.CodeAnalysis.SetsRequiredMembersAttribute"] = "internal sealed class SetsRequiredMembersAttribute : System.Attribute { }"
        };

        public static CSharpCompilation Add(CSharpCompilation compilation, CSharpParseOptions parse)
        {
            var code = new StringBuilder();
            foreach (var pair in Sources)
            {
                if (Exists(compilation, pair.Key))
                    continue;
                string space = pair.Key.Substring(0, pair.Key.LastIndexOf('.'));
                code.Append("namespace ").Append(space).Append(" { ").Append(pair.Value).Append(" }\n");
            }
            return code.Length == 0 ? compilation : compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText(code.ToString(), parse));
        }

        private static bool Exists(CSharpCompilation compilation, string name) =>
            compilation.Assembly.GetTypeByMetadataName(name) != null
            || compilation.SourceModule.ReferencedAssemblySymbols
                .Any(a => a.GetTypeByMetadataName(name)?.DeclaredAccessibility == Accessibility.Public);
    }
}
