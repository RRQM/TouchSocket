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


namespace TouchSocket.Core;

/// <summary>
/// 为源生成的插件方法提供无需参数数组的调用入口。
/// </summary>
public interface IPluginMethodInvoker
{
    /// <summary>
    /// 调用插件方法，异步边界和插件链由插件管理器维护。
    /// </summary>
    /// <param name="instance">插件实例。</param>
    /// <param name="sender">发送者。</param>
    /// <param name="e">事件参数。</param>
    /// <returns>插件返回的任务。</returns>
    Task InvokePluginAsync(object instance, object sender, PluginEventArgs e);
}
