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
using Microsoft.CodeAnalysis.CSharp;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace TouchSocket;

public readonly struct CodeSpace : IDisposable
{
    private readonly StringBuilder m_stringBuilder;

    public CodeSpace(StringBuilder stringBuilder)
    {
        this.m_stringBuilder = stringBuilder;
        this.m_stringBuilder.AppendLine("{");
    }
    public void Dispose()
    {
        this.m_stringBuilder?.AppendLine("}");
    }
}

internal static class SourceProductionContextExtension
{
    public static void AddSource(this SourceProductionContext sourceProductionContext, CodeBuilder builder)
    {
        if (builder.ToSourceText(out var sourceCode))
        {
            sourceProductionContext.AddSource(builder.GetFileName(), sourceCode);
        }
    }
}

internal static class Utils
{
    public const string DependencyPropertyBase = "TouchSocket.Core.DependencyPropertyBase";
    public const string GeneratorPackageAttributeTypeName = "TouchSocket.Core.GeneratorPackageAttribute";
    public const string IPackageTypeName = "TouchSocket.Core.IPackage";
    public const string Task = "System.Threading.Tasks.Task";
    #region 获取程序集资源

    /// <summary>
    /// 获取程序集中的嵌入资源内容
    /// </summary>
    /// <param name="resourceName">资源名称，如果为null则返回所有资源名称</param>
    /// <returns>资源内容或资源名称列表</returns>
    public static string GetEmbeddedResourceContent(string resourceName)
    {
        var assembly = Assembly.GetExecutingAssembly();
        var resourceNames = assembly.GetManifestResourceNames();

        // 查找匹配的资源
        var targetResource = resourceNames.FirstOrDefault(name =>
            name.Equals(resourceName, StringComparison.OrdinalIgnoreCase) ||
            name.EndsWith($".{resourceName}", StringComparison.OrdinalIgnoreCase));

        if (string.IsNullOrEmpty(targetResource))
        {
            return null;
        }

        try
        {
            using (var stream = assembly.GetManifestResourceStream(targetResource))
            {
                if (stream == null)
                {
                    return null;
                }

                using (var reader = new StreamReader(stream, Encoding.UTF8))
                {
                    return reader.ReadToEnd();
                }
            }
        }
        catch
        {
            return null;
        }
    }

    public static string[] GetManifestResourceNames()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var resourceNames = assembly.GetManifestResourceNames();
        return resourceNames;
    }
    #endregion

    public static bool EqualsWithFullName(this ISymbol symbol, string fullName)
    {
        return symbol.ToDisplayString().Equals(fullName);
    }

    public static string GetAccessModifierString(this Accessibility accessibility)
    {
        return accessibility switch
        {
            Accessibility.Public => "public",
            Accessibility.Private => "private",
            Accessibility.Protected => "protected",
            Accessibility.Internal => "internal",
            Accessibility.ProtectedOrInternal => "protected internal",
            Accessibility.ProtectedAndInternal => "private protected",
            _ => string.Empty,
        };
    }

    /// <summary>
    /// 生成与运行时方法查找一致的成员名。泛型参数类型的元数据名包含元数，不包含具体类型实参。
    /// </summary>
    public static string GetDeterminantName(this IMethodSymbol methodInfo)
    {
        return GenerateKey(methodInfo);
    }

    public static string GetGeneratedCodeString()
    {
        return $"[global::System.CodeDom.Compiler.GeneratedCode(\"{Assembly.GetExecutingAssembly().FullName}\", \"{Assembly.GetExecutingAssembly().GetName().Version}\")]";
    }

    public static ITypeSymbol GetNullableType(this ITypeSymbol typeSymbol)
    {
        // 如果是可空值类型（Nullable<T>），返回T
        if (typeSymbol is INamedTypeSymbol namedTypeSymbol && namedTypeSymbol.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
        {
            return namedTypeSymbol.TypeArguments.Length == 1 ? namedTypeSymbol.TypeArguments[0] : typeSymbol;
        }

        // 如果是可空引用类型（T?），去除可空标注，返回T
        if (typeSymbol.NullableAnnotation == NullableAnnotation.Annotated)
        {
            return typeSymbol.WithNullableAnnotation(NullableAnnotation.None);
        }

        // 其他情况直接返回原类型
        return typeSymbol;
    }

    public static INamedTypeSymbol GetRealReturnType(this IMethodSymbol method)
    {
        if (!method.HasReturn())
        {
            return default;
        }

        if (method.ReturnType is not INamedTypeSymbol returnTypeSymbol)
        {
            return default;
        }

        if (returnTypeSymbol.IsGenericType && returnTypeSymbol.IsInheritFrom(Utils.Task))
        {
            returnTypeSymbol = returnTypeSymbol.TypeArguments[0] as INamedTypeSymbol;
        }

        if (returnTypeSymbol.IsValueType)
        {
            return returnTypeSymbol;
        }
        else
        {
            return returnTypeSymbol.GetNullableType() as INamedTypeSymbol;
        }
    }

    //    return namedTypeSymbol;
    //}
    /// <summary>
    /// 生成可用于 typeof 和类型转换的完全限定类型表达式。
    /// 保留可空值类型，去掉引用类型可空标注，并将 dynamic（含嵌套）归一化为 global::System.Object，将命名元组归一化为底层 ValueTuple。
    /// </summary>
    public static string GetTypeofString(this ITypeSymbol typeSymbol)
    {
        var type = typeSymbol.IsValueType ? typeSymbol : typeSymbol.GetNullableType();
        if (type is IDynamicTypeSymbol)
        {
            return "global::System.Object";
        }

        if (type is IArrayTypeSymbol)
        {
            var ranks = new StringBuilder();
            var element = type;
            while (element is IArrayTypeSymbol arrayType)
            {
                ranks.Append('[');
                if (arrayType.Rank > 1)
                {
                    ranks.Append(',', arrayType.Rank - 1);
                }
                ranks.Append(']');
                element = arrayType.ElementType;
            }
            return GetTypeofString(element) + ranks.ToString();
        }

        if (type is IPointerTypeSymbol pointerType)
        {
            return GetTypeofString(pointerType.PointedAtType) + "*";
        }

        if (type is INamedTypeSymbol namedType)
        {
            if (namedType.IsTupleType && namedType.TupleUnderlyingType != null)
            {
                return GetTypeofString(namedType.TupleUnderlyingType);
            }

            if (namedType.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T && namedType.TypeArguments.Length == 1)
            {
                return GetTypeofString(namedType.TypeArguments[0]) + "?";
            }

            if (ContainsDynamicOrTuple(namedType))
            {
                return FormatNamedTypeForTypeof(namedType);
            }
        }

        return type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
    }

    private static bool ContainsDynamicOrTuple(ITypeSymbol type)
    {
        return type switch
        {
            IDynamicTypeSymbol => true,
            IArrayTypeSymbol array => ContainsDynamicOrTuple(array.ElementType),
            IPointerTypeSymbol pointer => ContainsDynamicOrTuple(pointer.PointedAtType),
            INamedTypeSymbol named => named.IsTupleType
                || (named.ContainingType != null && ContainsDynamicOrTuple(named.ContainingType))
                || named.TypeArguments.Any(ContainsDynamicOrTuple),
            _ => false
        };
    }

    private static string FormatNamedTypeForTypeof(INamedTypeSymbol namedType)
    {
        var sb = new StringBuilder();
        if (namedType.ContainingType != null)
        {
            sb.Append(FormatNamedTypeForTypeof(namedType.ContainingType));
            sb.Append('.');
        }
        else if (namedType.ContainingNamespace != null && !namedType.ContainingNamespace.IsGlobalNamespace)
        {
            sb.Append(namedType.ContainingNamespace.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));
            sb.Append('.');
        }
        else
        {
            sb.Append("global::");
        }

        sb.Append(SyntaxFacts.GetKeywordKind(namedType.Name) != SyntaxKind.None ? "@" + namedType.Name : namedType.Name);

        if (namedType.TypeArguments.Length > 0)
        {
            sb.Append('<');
            for (var i = 0; i < namedType.TypeArguments.Length; i++)
            {
                if (i > 0)
                {
                    sb.Append(", ");
                }
                sb.Append(GetTypeofString(namedType.TypeArguments[i]));
            }
            sb.Append('>');
        }

        return sb.ToString();
    }

    //    if (typeSymbol.NullableAnnotation == NullableAnnotation.Annotated)
    //    {
    //        if (namedTypeSymbol.TypeArguments.Any())
    //        {
    //            return namedTypeSymbol.TypeArguments.First();
    //        }
    //        else
    //        {
    //            return namedTypeSymbol.OriginalDefinition;
    //        }
    //    }
    public static bool HasAttribute(this ISymbol symbol, INamedTypeSymbol attribute)
    {
        foreach (var attr in symbol.GetAttributes())
        {
            var attrClass = attr.AttributeClass;
            if (attrClass != null && attrClass.ToDisplayString() == attribute.ToDisplayString())
            {
                return true;
            }
        }
        return false;
    }

    //    if (namedTypeSymbol.SpecialType == SpecialType.System_Nullable_T)
    //    {
    //        return namedTypeSymbol.TypeArguments.First();
    //    }
    public static bool HasAttribute(this ISymbol symbol, string attribute)
    {
        return symbol.HasAttribute(attribute, out _);
    }

    //    //Debugger.Launch();
    //    var namedTypeSymbol = (INamedTypeSymbol)typeSymbol;
    public static bool HasAttribute(this ISymbol symbol, string attribute, out AttributeData attributeData)
    {
        foreach (var attr in symbol.GetAttributes())
        {
            var attrClass = attr.AttributeClass;
            if (attrClass != null && attrClass.ToDisplayString() == attribute)
            {
                attributeData = attr;
                return true;
            }
        }
        attributeData = default;
        return false;
    }

    //public static ITypeSymbol GetNullableType(this ITypeSymbol typeSymbol)
    //{
    public static bool HasAttributes(this ISymbol symbol, string attribute, out IEnumerable<AttributeData> attributeDatas)
    {
        var list = new List<AttributeData>();
        foreach (var attr in symbol.GetAttributes())
        {
            var attrClass = attr.AttributeClass;
            if (attrClass != null && attrClass.ToDisplayString() == attribute)
            {
                list.Add(attr);
            }
        }

        if (list.Count > 0)
        {
            attributeDatas = list;
            return true;
        }
        attributeDatas = default;
        return false;
    }

    public static bool HasFlags(int value, int flag)
    {
        return (value & flag) == flag;
    }

    public static bool HasReturn(this IMethodSymbol method)
    {
        if (method.ReturnsVoid || method.ReturnType.ToDisplayString() == typeof(Task).FullName || method.ReturnType.ToDisplayString() == typeof(ValueTask).FullName)
        {
            return false;
        }
        return true;
    }

    public static bool IsDependencyProperty(ITypeSymbol typeSymbol)
    {
        return typeSymbol.IsInheritFrom(Utils.DependencyPropertyBase);
    }
    public static bool IsInheritFrom(this ITypeSymbol typeSymbol, string baseType)
    {
        if (typeSymbol.ToDisplayString() == baseType)
        {
            return true;
        }

        if (typeSymbol.BaseType != null)
        {
            var b = IsInheritFrom(typeSymbol.BaseType, baseType);
            if (b)
            {
                return true;
            }
        }

        foreach (var item in typeSymbol.AllInterfaces)
        {
            var b = IsInheritFrom(item, baseType);
            if (b)
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsReadOnlyMemory(this ITypeSymbol typeSymbol, out ITypeSymbol elementType)
    {
        elementType = null;

        // 确保是命名类型符号
        if (typeSymbol is not INamedTypeSymbol fieldType)
        {
            return false;
        }

        // 检查原始定义的元数据名称和命名空间
        var originalDefinition = fieldType.OriginalDefinition;
        if (originalDefinition.MetadataName != "ReadOnlyMemory`1" ||
            originalDefinition.ContainingNamespace?.ToDisplayString() != "System")
        {
            return false;
        }

        // 验证类型参数数量并获取元素类型
        if (fieldType.TypeArguments.Length == 1)
        {
            elementType = fieldType.TypeArguments[0];
            return true;
        }

        return false;
    }
    #region 注释
    public static IEnumerable<string> GetXmlSummary(this ISymbol symbol)
    {
        var xmlDoc = symbol.GetDocumentationCommentXml();
        if (string.IsNullOrWhiteSpace(xmlDoc))
        {
            return [];
        }

        return ExtractSummaryFromXml(xmlDoc);
    }

    private static IEnumerable<string> ExtractSummaryFromXml(string xmlDoc)
    {
        try
        {
            var parsed = XElement.Parse(xmlDoc);
            var summaryElement = parsed.Element("summary");

            if (summaryElement != null)
            {
                return summaryElement.Value
                    .Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(line => line.Trim())
                    .Where(line => !string.IsNullOrWhiteSpace(line));
            }
            return [];
        }
        catch
        {
            return [];
        }
    }

    #endregion
    public static bool IsUnmanagedType(this ITypeSymbol type)
    {
        // 使用HashSet防止递归循环引用
        var visited = new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default);
        return IsUnmanagedTypeCore(type, visited);
    }

    public static string MakeIdentifier(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return string.Empty;
        }

        // 替换非法字符，允许 Unicode 字母、数字和下划线
        var result = Regex.Replace(input, @"[^\p{L}\p{N}_]", "_");

        // 如果结果以数字开头，则添加前缀 _
        if (char.IsDigit(result.First()))
        {
            result = "_" + result;
        }

        return result;
    }

    /// <summary>
    /// 将字符串首字母转换为小写（驼峰命名）。
    /// </summary>
    /// <param name="str">要转换的字符串。</param>
    /// <returns>首字母小写的字符串。</returns>
    public static string RenameCamelCase(this string str)
    {
        var firstChar = str[0];

        if (firstChar == char.ToLowerInvariant(firstChar))
        {
            return str;
        }

        var name = str.ToCharArray();
        name[0] = char.ToLowerInvariant(firstChar);

        return new string(name);
    }

    /// <summary>
    /// 将字符串首字母转换为大写（帕斯卡命名）。
    /// </summary>
    /// <param name="str">要转换的字符串。</param>
    /// <returns>首字母大写的字符串。</returns>
    public static string RenamePascalCase(this string str)
    {
        str = str.ToLower();
        if (string.IsNullOrEmpty(str))
        {
            return string.Empty;
        }

        var firstChar = str[0];

        if (firstChar == char.ToUpperInvariant(firstChar))
        {
            return str;
        }

        var name = str.ToCharArray();
        name[0] = char.ToUpperInvariant(firstChar);

        return new string(name);
    }

    private static string GenerateKey(IMethodSymbol method)
    {
        var parameterTypes = method.Parameters.Select(p => p.Type).ToArray(); // 使用类型名称
        return GenerateKey(method.Name, parameterTypes);
    }

    private static string GenerateKey(string methodName, ITypeSymbol[] parameterTypes)
    {
        // 将参数类型名称转换为合法的标识符
        var parameterTypeNames = string.Join("_", parameterTypes.Select(static t => MakeIdentifier(GetRuntimeTypeName(t))));
        return $"{MakeIdentifier(methodName)}_{parameterTypeNames}";
    }

    /// <summary>按反射的 Type.Name 还原数组秩、动态类型和泛型元数，避免不同的调用入口使用不同的键。</summary>
    private static string GetRuntimeTypeName(ITypeSymbol type) => type switch
    {
        IDynamicTypeSymbol => "Object",
        IArrayTypeSymbol array => GetRuntimeTypeName(array.ElementType) + "[" + new string(',', array.Rank - 1) + "]",
        IPointerTypeSymbol pointer => GetRuntimeTypeName(pointer.PointedAtType) + "*",
        _ => type.MetadataName
    };
    private static bool IsPrimitiveType(this ITypeSymbol type)
    {
        var specialType = type.SpecialType;
        return specialType switch
        {
            SpecialType.System_SByte => true,
            SpecialType.System_Byte => true,
            SpecialType.System_Int16 => true,
            SpecialType.System_UInt16 => true,
            SpecialType.System_Int32 => true,
            SpecialType.System_UInt32 => true,
            SpecialType.System_Int64 => true,
            SpecialType.System_UInt64 => true,
            SpecialType.System_Char => true,
            SpecialType.System_Single => true,
            SpecialType.System_Double => true,
            SpecialType.System_Decimal => true,
            SpecialType.System_Boolean => true,
            SpecialType.System_IntPtr => true,
            SpecialType.System_UIntPtr => true,
            _ => false
        };
    }

    private static bool IsUnmanagedTypeCore(ITypeSymbol type, HashSet<ITypeSymbol> visited)
    {
        // 1. 基本值类型
        if (type.IsPrimitiveType())
        {
            return true;
        }

        // 2. 枚举类型
        if (type.TypeKind == TypeKind.Enum)
        {
            return true;
        }

        // 3. 指针类型
        if (type is IPointerTypeSymbol)
        {
            return true;
        }

        // 4. 类型参数（带unmanaged约束）
        if (type is ITypeParameterSymbol typeParam && typeParam.HasUnmanagedTypeConstraint)
        {
            return true;
        }

        // 5. 结构体（递归检查字段）
        if (type.IsValueType && type.TypeKind == TypeKind.Struct)
        {
            // 防止递归循环
            if (!visited.Add(type))
            {
                return false;
            }

            try
            {
                foreach (var member in type.GetMembers())
                {
                    if (member is IFieldSymbol field && !field.IsStatic)
                    {
                        // 5.1 固定缓冲区处理
                        if (field.IsFixedSizeBuffer)
                        {
                            var bufferType = (IArrayTypeSymbol)field.Type;
                            if (!IsUnmanagedTypeCore(bufferType.ElementType, visited))
                            {
                                return false;
                            }
                        }
                        // 5.2 常规字段处理
                        else if (!IsUnmanagedTypeCore(field.Type, visited))
                        {
                            return false;
                        }
                    }
                }
                return true; // 所有字段均满足非托管条件
            }
            finally
            {
                visited.Remove(type);
            }
        }

        return false;
    }
    #region 类型判断

    public static bool IsArray(this ITypeSymbol namedTypeSymbol)
    {
        return namedTypeSymbol.TypeKind == TypeKind.Array;
    }

    public static bool IsDictionary(this INamedTypeSymbol namedTypeSymbol)
    {
        //Debugger.Launch();
        if (!namedTypeSymbol.IsGenericType)
        {
            return false;
        }
        if (namedTypeSymbol.ConstructedFrom.ToDisplayString() == "System.Collections.Generic.Dictionary<TKey, TValue>")
        {
            return true;
        }
        return false;
    }
    public static bool IsGuid(this ITypeSymbol typeSymbol)
    {
        return typeSymbol.IsInheritFrom(typeof(Guid).ToString());
    }

    public static bool IsList(this INamedTypeSymbol namedTypeSymbol)
    {
        //Debugger.Launch();
        if (!namedTypeSymbol.IsGenericType)
        {
            return false;
        }
        if (namedTypeSymbol.ConstructedFrom.ToDisplayString() == "System.Collections.Generic.List<T>")
        {
            return true;
        }
        return false;
    }

    public static bool IsPrimitiveAndString(this ITypeSymbol typeSymbol)
    {
        switch (typeSymbol.SpecialType)
        {
            case SpecialType.System_Boolean:
            case SpecialType.System_Char:
            case SpecialType.System_SByte:

            case SpecialType.System_Byte:

            case SpecialType.System_Int16:

            case SpecialType.System_UInt16:

            case SpecialType.System_Int32:

            case SpecialType.System_UInt32:

            case SpecialType.System_Int64:

            case SpecialType.System_UInt64:

            case SpecialType.System_Decimal:

            case SpecialType.System_Single:

            case SpecialType.System_Double:

            case SpecialType.System_String:
            case SpecialType.System_DateTime:
                return true;

            case SpecialType.System_Nullable_T:
                return typeSymbol.GetNullableType().IsPrimitiveAndString();

            default:
                return false;
        }
    }

    public static bool IsString(this ITypeSymbol typeSymbol)
    {
        return typeSymbol.SpecialType == SpecialType.System_String;
    }

    public static bool IsTimeSpan(this ITypeSymbol typeSymbol)
    {
        return typeSymbol.IsInheritFrom(typeof(TimeSpan).ToString());
    }

    public static bool IsVoid(this ITypeSymbol typeSymbol)
    {
        return typeSymbol.SpecialType == SpecialType.System_Void;
    }
    #endregion 类型判断
}
internal abstract class CodeBuilder
{
    public abstract string Id { get; }

    public virtual IEnumerable<string> Usings
    {
        get
        {
            yield return "using System;";
            yield return "using System.Diagnostics;";
            yield return "using TouchSocket.Core;";
            yield return "using System.Threading;";
            yield return "using System.Collections.Generic;";
            yield return "using System.Threading.Tasks;";
        }
    }
    public static string ReplaceGeneratedCode(string code)
    {
        return code.Replace("/*GeneratedCode*/", $"[global::System.CodeDom.Compiler.GeneratedCode(\"TouchSocket.SourceGenerator\",\"{Assembly.GetExecutingAssembly().GetName().Version.ToString()}\")]");
    }

    public static StringBuilder ReplaceGeneratedCode(StringBuilder codeBuilder)
    {
        return codeBuilder.Replace("/*GeneratedCode*/", $"[global::System.CodeDom.Compiler.GeneratedCode(\"TouchSocket.SourceGenerator\",\"{Assembly.GetExecutingAssembly().GetName().Version.ToString()}\")]");
    }

    public abstract string GetFileName();

    public bool ToSourceText(out string sourceCode)
    {
        var codeBuilder = this.CreateCodeStringBuilder();

        if (this.GeneratorCode(codeBuilder))
        {
            codeBuilder = ReplaceGeneratedCode(codeBuilder);

            var tree = CSharpSyntaxTree.ParseText(codeBuilder.ToString());
            var root = tree.GetRoot().NormalizeWhitespace();
            var ret = root.ToFullString();

            sourceCode = ret;
            return true;
        }

        sourceCode = null;
        return false;
    }

    protected CodeSpace CreateCodeSpace(StringBuilder codeBuilder)
    {
        return new CodeSpace(codeBuilder);
    }

    protected StringBuilder CreateCodeStringBuilder()
    {
        var codeBuilder = new StringBuilder();
        codeBuilder.AppendLine("/*");
        codeBuilder.AppendLine("此代码由工具直接生成，非必要请不要修改此处代码");
        codeBuilder.AppendLine("*/");
        codeBuilder.AppendLine("#pragma warning disable");

        foreach (var item in this.Usings)
        {
            codeBuilder.AppendLine(item);
        }

        return codeBuilder;
    }

    protected abstract bool GeneratorCode(StringBuilder codeBuilder);
}

internal class CodeBuilderEqualityComparer<T> : IEqualityComparer<T> where T : CodeBuilder
{
    public static CodeBuilderEqualityComparer<T> Default { get; } = new CodeBuilderEqualityComparer<T>();

    public bool Equals(T x, T y)
    {
        return x.Id.Equals(y.Id);
    }

    public int GetHashCode(T obj)
    {
        return obj.Id.GetHashCode();
    }
}

internal abstract class TypeCodeBuilder<T> : CodeBuilder where T : class, ITypeSymbol
{
    public TypeCodeBuilder(T typeSymbol)
    {
        this.TypeSymbol = typeSymbol;
    }
    public override string Id => this.TypeSymbol.ToDisplayString();

    public T TypeSymbol { get; }

    public override string GetFileName()
    {
        return $"{this.Id}.g.cs";
    }

    protected CodeSpace CreateNamespace(StringBuilder codeBuilder)
    {
        if (this.TypeSymbol.ContainingNamespace.IsGlobalNamespace)
        {
            return new CodeSpace();
        }

        codeBuilder.AppendLine($"namespace {this.TypeSymbol.ContainingNamespace}");
        return new CodeSpace(codeBuilder);
    }

    protected CodeSpace CreateNamespace(StringBuilder codeBuilder, string namespaceString)
    {
        codeBuilder.AppendLine($"namespace {namespaceString}");
        return new CodeSpace(codeBuilder);
    }

    protected CodeSpace CreateNamespaceIfNotGlobalNamespace(StringBuilder codeBuilder, string namespaceString)
    {
        if (this.TypeSymbol.ContainingNamespace.IsGlobalNamespace)
        {
            return new CodeSpace();
        }

        codeBuilder.AppendLine($"namespace {namespaceString}");
        return new CodeSpace(codeBuilder);
    }
}
