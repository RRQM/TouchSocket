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
/// 控制台行为信息。
/// </summary>
public readonly struct ConsoleActionInfo
{
    /// <summary>
    /// 初始化<see cref="ConsoleActionInfo"/>结构体。
    /// </summary>
    /// <param name="description">行为描述。</param>
    /// <param name="fullOrder">完整命令。</param>
    /// <param name="action">执行的动作。</param>
    public ConsoleActionInfo(string description, string fullOrder, Func<Task> action)
    {
        this.FullOrder = fullOrder;
        this.Action = action ?? throw new ArgumentNullException(nameof(action));
        this.ActionWithArguments = _ => action.Invoke();
        this.Description = description ?? throw new ArgumentNullException(nameof(description));
    }

    /// <summary>
    /// 初始化接收命令参数的<see cref="ConsoleActionInfo"/>结构体。
    /// </summary>
    /// <param name="description">行为描述。</param>
    /// <param name="fullOrder">完整命令。</param>
    /// <param name="action">执行的动作，参数不包含指令本身。</param>
    public ConsoleActionInfo(string description, string fullOrder, Func<string[], Task> action)
    {
        this.FullOrder = fullOrder;
        this.ActionWithArguments = action ?? throw new ArgumentNullException(nameof(action));
        this.Action = () => action.Invoke(Array.Empty<string>());
        this.Description = description ?? throw new ArgumentNullException(nameof(description));
    }

    /// <summary>
    /// 获取控制台行为对应的无参动作。对于带参动作，以空参数数组执行。
    /// </summary>
    public Func<Task> Action { get; }

    /// <summary>
    /// 获取控制台行为对应的带参动作，参数不包含指令本身。
    /// </summary>
    public Func<string[], Task> ActionWithArguments { get; }

    /// <summary>
    /// 获取控制台行为描述。
    /// </summary>
    public string Description { get; }

    /// <summary>
    /// 获取完整命令。
    /// </summary>
    public string FullOrder { get; }
}
