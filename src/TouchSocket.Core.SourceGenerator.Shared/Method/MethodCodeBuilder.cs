// ------------------------------------------------------------------------------
// 此代码版权（除特别声明或在XREF结尾的命名空间的代码）归作者本人若汝棋茗所有
// 源代码使用协议遵循本仓库的开源协议及附加协议，若本仓库没有设置，则按MIT开源协议授权
// CSDN博客：https://blog.csdn.net/qq_40374647
// 哔哩哔哩视频：https://space.bilibili.com/94253567
// Gitee源代码仓库：https://gitee.com/RRQM_Home
// Github源代码仓库：https://github.com/RRQM
// API首页：https://touchsocket.net/
// 交流QQ群：234762506
// 感谢您的下载和使用
// ------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using System.Collections.Generic;
using System.Text;

namespace TouchSocket;

internal abstract class MethodCodeBuilder : TypeCodeBuilder<INamedTypeSymbol>
{
    protected MethodCodeBuilder(INamedTypeSymbol typeSymbol) : base(typeSymbol)
    {
    }

    /// <summary>为委托和调用器生成相同的实参。输出参数不读取占位值，动态参数按声明的对象类型参与重载选择。</summary>
    protected static List<string> BuildArguments(StringBuilder codeBuilder, IMethodSymbol method)
    {
        var arguments = new List<string>(method.Parameters.Length);
        for (var i = 0; i < method.Parameters.Length; i++)
        {
            var parameter = method.Parameters[i];
            var type = parameter.Type.GetTypeofString();
            if (parameter.RefKind == RefKind.Out)
            {
                codeBuilder.AppendLine($"{type} arg{i};");
            }
            else if (parameter.Type.IsValueType && parameter.Type.OriginalDefinition.SpecialType != SpecialType.System_Nullable_T)
            {
                codeBuilder.AppendLine($"var arg{i}=System.Runtime.CompilerServices.Unsafe.Unbox<{type}>(ps[{i}]);");
            }
            else
            {
                codeBuilder.AppendLine($"var arg{i}=({type})ps[{i}];");
            }

            arguments.Add(parameter.RefKind switch
            {
                RefKind.Out => $"out arg{i}",
                RefKind.Ref => $"ref arg{i}",
                RefKind.None => $"arg{i}",
                _ => $"in arg{i}"
            });
        }
        return arguments;
    }

    protected string GetGeneratorTypeName()
    {
        var typeName = $"__{Utils.MakeIdentifier(this.TypeSymbol.ToDisplayString())}MethodExtension";

        return typeName;
    }

    public override string Id => this.TypeSymbol.ToDisplayString();
    protected virtual string GeneratorTypeNamespace => "TouchSocket.Core.__Internals";
}
