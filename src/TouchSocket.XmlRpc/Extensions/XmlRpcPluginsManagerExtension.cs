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

using Microsoft.Extensions.DependencyInjection;
using TouchSocket.Rpc;
using TouchSocket.XmlRpc;

namespace TouchSocket.Core;

/// <summary>
/// XmlRpc插件管理器扩展
/// </summary>
public static class XmlRpcPluginManagerExtension
{
    /// <summary>
    /// 使用XmlRpc的插件。仅服务器可用。
    /// </summary>
    /// <param name="pluginManager">插件管理器</param>
    /// <param name="options">XmlRpc配置选项</param>
    /// <returns>XmlRpc解析插件</returns>
    public static XmlRpcParserPlugin UseXmlRpc(this IPluginManager pluginManager, Action<XmlRpcOption> options)
    {
        var option = new XmlRpcOption();

        options.Invoke(option);
        var plugin = new XmlRpcParserPlugin(pluginManager.ServiceProvider.GetService<IRpcServerProvider>(), option);
        pluginManager.Add(plugin);
        return plugin;
    }

    /// <summary>
    /// 使用XmlRpc的插件。仅服务器可用。
    /// </summary>
    /// <param name="pluginManager">插件管理器</param>
    /// <param name="url">XmlRpc的Url，默认为/xmlrpc</param>
    /// <returns>XmlRpc解析插件</returns>
    public static XmlRpcParserPlugin UseXmlRpc(this IPluginManager pluginManager, string url = "/xmlrpc")
    {
        return UseXmlRpc(pluginManager, (option) => option.SetAllowXmlRpc(url));
    }
}