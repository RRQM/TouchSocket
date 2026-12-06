//------------------------------------------------------------------------------
//  此代码版权（除特别声明或在XREF结尾的命名空间的代码）归作者本人若汝棋茗所有
//  源代码使用协议遵循本仓库的开源协议及附加协议，若本仓库没有设置，则按MIT开源协议授权
//  CSDN博客：https://blog.csdn.net/qq_40374647
//  哔哩哔哩视频：https://space.bilibili.com/94253567
//  Gitee源代码仓库：https://gitee.com/RRQM_Home
//  Github源代码仓库：https://github.com/RRQM
//  API首页：https://touchsocket.net/
//  交流QQ群：234762506
//  感谢您的下载和使用
//------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using TouchSocket.Rpc;

namespace TouchSocket.SourceGenerator;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class RpcAnalyzer : DiagnosticAnalyzer
{
    #region DiagnosticDescriptors

    private static readonly DiagnosticDescriptor s_rule_Rpc0001 = new DiagnosticDescriptor(
        "Rpc0001",
        "Attribute constructor values are ignored",
        "{0} sets values through its constructor. The source generator ignores these values, which may cause calls to fail. Use named arguments instead, for example: MethodInvoke = true.",
        "Rpc", DiagnosticSeverity.Warning, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor s_rule_Rpc0002 = new DiagnosticDescriptor(
        "Rpc0002",
        "RPC method cannot be static",
        "RPC method {0} is static. Remove static from the method.",
        "Rpc", DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor s_rule_Rpc0003 = new DiagnosticDescriptor(
       "Rpc0003",
       "Async RPC method cannot return void",
       "Async RPC method {0} returns void. Change its return type to Task.",
       "Rpc", DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor s_rule_Rpc0004 = new DiagnosticDescriptor(
       "Rpc0004",
       "RPC method overloads are not allowed",
       "RPC method {0} has overloads. Use a different name for each RPC method.",
       "Rpc", DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor s_rule_Rpc0005 = new DiagnosticDescriptor(
       "Rpc0005",
       "RPC parameters cannot use ref, out, or in",
       "RPC method {0} has a ref, out, or in parameter. Remove these modifiers from its parameters.",
       "Rpc", DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor s_rule_Rpc0006 = new DiagnosticDescriptor(
      "Rpc0006",
      "RPC parameter needs FromServices",
      "Parameter {1} of RPC method {0} is an interface or abstract class. Add [FromServices] to the parameter.",
      "Rpc", DiagnosticSeverity.Error, isEnabledByDefault: true);

    #endregion DiagnosticDescriptors

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics
    {
        get
        {
            return ImmutableArray.Create(
        s_rule_Rpc0001,
        s_rule_Rpc0002,
        s_rule_Rpc0003,
        s_rule_Rpc0004,
        s_rule_Rpc0005,
        s_rule_Rpc0006
        );
        }
    }

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        // TODO: Consider registering other actions that act on syntax instead of or in addition to symbols
        // See https://github.com/dotnet/roslyn/blob/main/docs/analyzers/Analyzer%20Actions%20Semantics.md for more information
        context.RegisterSymbolAction(AnalyzeSymbol, SymbolKind.NamedType);
    }

    private static void AnalyzeSymbol(SymbolAnalysisContext context)
    {
        // TODO: Replace the following code with your own analysis, generating Diagnostic objects for any issues you find
        var namedTypeSymbol = (INamedTypeSymbol)context.Symbol;

        if (namedTypeSymbol.TypeKind == TypeKind.Interface && RpcUtils.IsRpcApiInterface(namedTypeSymbol))
        {
            foreach (var methodSymbol in namedTypeSymbol.GetMembers().OfType<IMethodSymbol>())
            {
                var att = RpcUtils.GetRpcAttribute(methodSymbol);
                if (att != null && att.ConstructorArguments.Length > 0)
                {
                    context.ReportDiagnostic(Diagnostic.Create(s_rule_Rpc0001, att.ApplicationSyntaxReference.GetSyntax().GetLocation(), att.AttributeClass.Name));
                }
            }
        }
        //Debugger.Launch();
        if (namedTypeSymbol.AllInterfaces.Any(a => a.ToDisplayString() == RpcServerSourceGenerator.IRpcServerTypeName))
        {
            var names = new List<string>();
            CollectInheritedRpcMethodNames(namedTypeSymbol, names);
            foreach (var methodSymbol in namedTypeSymbol.GetMembers().OfType<IMethodSymbol>())
            {
                var att = RpcUtils.GetRpcAttribute(methodSymbol);
                if (att != null)//具有rpc特性
                {
                    if (methodSymbol.IsStatic)//静态
                    {
                        context.ReportDiagnostic(Diagnostic.Create(s_rule_Rpc0002, methodSymbol.Locations[0], methodSymbol.Name));
                    }

                    foreach (var item in methodSymbol.Parameters)
                    {
                        if (item.RefKind != RefKind.None)
                        {
                            context.ReportDiagnostic(Diagnostic.Create(s_rule_Rpc0005, methodSymbol.Locations[0], methodSymbol.Name));
                        }

                        var type = item.Type;
                        if ((type.TypeKind == TypeKind.Interface || type.IsAbstract) && (!type.IsInheritFrom(RpcUtils.ICallContextTypeName)))
                        {
                            if (!item.HasAttribute(RpcUtils.FromServicesAttributeName))
                            {
                                context.ReportDiagnostic(Diagnostic.Create(s_rule_Rpc0006, methodSymbol.Locations[0], methodSymbol.Name, item.Name));
                            }
                        }
                    }

                    if (names.Contains(methodSymbol.Name))//有重载
                    {
                        context.ReportDiagnostic(Diagnostic.Create(s_rule_Rpc0004, methodSymbol.Locations[0], methodSymbol.Name));
                    }
                    else
                    {
                        names.Add(methodSymbol.Name);
                    }
                }

                if (methodSymbol.ReturnsVoid && methodSymbol.IsAsync)
                {
                    context.ReportDiagnostic(Diagnostic.Create(s_rule_Rpc0003, methodSymbol.Locations[0], methodSymbol.Name));
                }
            }
        }
    }

    private static void CollectInheritedRpcMethodNames(INamedTypeSymbol typeSymbol, List<string> names)
    {
        //issue：https://gitee.com/RRQM_Home/TouchSocket/issues/IDR7VC

        var baseType = typeSymbol.BaseType;
        while (baseType != null)
        {
            foreach (var method in baseType.GetMembers().OfType<IMethodSymbol>())
            {
                var att = RpcUtils.GetRpcAttribute(method);
                if (att != null && !names.Contains(method.Name))
                {
                    names.Add(method.Name);
                }
            }
            baseType = baseType.BaseType;
        }

        foreach (var iface in typeSymbol.AllInterfaces)
        {
            foreach (var method in iface.GetMembers().OfType<IMethodSymbol>())
            {
                var att = RpcUtils.GetRpcAttribute(method);
                if (att != null && !names.Contains(method.Name))
                {
                    names.Add(method.Name);
                }
            }
        }
    }
}
