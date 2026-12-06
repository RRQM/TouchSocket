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

namespace TouchSocket;

internal static class DiagnosticDescriptors
{
    #region IPackage

    public static readonly DiagnosticDescriptor m_rule_Package0001 = new DiagnosticDescriptor(
"Package0001",
"Invalid IPackage type",
"Only structs can implement IPackage directly. Classes must inherit from PackageBase, directly or through a base class.",
"Package", DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor m_rule_Package0002 = new DiagnosticDescriptor(
"Package0002",
"Unsupported package member type",
"Property {0} has type {1}, which does not implement IPackage. Nested package types must implement IPackage.",
"Package", DiagnosticSeverity.Error, isEnabledByDefault: true);

    #endregion IPackage

    #region ByteBlock

    #endregion ByteBlock

    #region Plugin

    public static readonly DiagnosticDescriptor m_rule_Plugin0001 = new DiagnosticDescriptor(
"Plugin0001",
"Invalid plugin method",
"A plugin method must return Task and have two parameters. The second parameter must inherit from PluginEventArgs.",
"Plugin", DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor m_rule_Plugin0002 = new DiagnosticDescriptor(
"Plugin0002",
"Generic plugin interface is not allowed",
"A plugin interface cannot be generic",
"Plugin", DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor m_rule_Plugin0003 = new DiagnosticDescriptor(
"Plugin0003",
"Plugin interface must have one method",
"A plugin interface must contain exactly one method",
"Plugin", DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor m_rule_Plugin0004 = new DiagnosticDescriptor(
"Plugin0004",
"Plugin interface needs DynamicMethod",
"Add [DynamicMethod] to the plugin interface",
"Plugin", DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor m_rule_Plugin0005 = new DiagnosticDescriptor(
"Plugin0005",
"Invalid plugin interface",
"Type {0} must be a plugin interface that inherits from IPlugin",
"Plugin", DiagnosticSeverity.Error, isEnabledByDefault: true);
    #endregion Plugin

    #region FastSerialize
    public static readonly DiagnosticDescriptor m_rule_FastSerialize0001 = new DiagnosticDescriptor(
"FastSerialize0001",
"Fast serialization requires IPackage",
"Type {0} does not implement IPackage. Implement IPackage to use source-generated Fast serialization.",
"FastSerialize", DiagnosticSeverity.Error, isEnabledByDefault: true);
    #endregion

    #region CodeAnalysis
    public static readonly DiagnosticDescriptor m_rule_CodeAnalysis0001 = new DiagnosticDescriptor(
"CodeAnalysis0001",
"Synchronous method may cause a deadlock",
"Method {0} blocks on an async call and may cause a deadlock. Use {0}Async instead. This method will be removed in the stable release.",
"CodeAnalysis", DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor m_rule_CodeAnalysis0002 = new DiagnosticDescriptor(
"CodeAnalysis0002",
"DependencyProperty should be static and read-only",
"Declare dependency property {0} as a static readonly field or a static property with no setter",
"CodeAnalysis", DiagnosticSeverity.Error, isEnabledByDefault: true);
    #endregion
}
