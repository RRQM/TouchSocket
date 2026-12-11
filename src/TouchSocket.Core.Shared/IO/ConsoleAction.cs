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
/// 控制台行为
/// </summary>
public sealed class ConsoleAction
{
    private readonly Dictionary<string, ConsoleActionInfo> m_actions = new Dictionary<string, ConsoleActionInfo>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 构造函数
    /// </summary>
    /// <param name="helpOrder">帮助信息指令，如："h|help|?"</param>
    public ConsoleAction(string helpOrder = "h|help|?")
    {
        this.HelpOrder = helpOrder;

        this.Add(helpOrder, TouchSocket.Core.Strings.ConsoleHelpDescription, this.ShowAll);

        this.ShowBanner();
    }

    /// <summary>
    /// 执行异常
    /// </summary>
    public event Action<Exception> OnException;

    /// <summary>
    /// 帮助信息指令
    /// </summary>
    public string HelpOrder { get; }

    /// <summary>
    /// 所有命令信息
    /// </summary>
    public IReadOnlyList<ConsoleActionInfo> AllActionInfos => this.m_actions.Values.Where(a => a.FullOrder != this.HelpOrder).ToList();

    /// <summary>
    /// 添加
    /// </summary>
    /// <param name="order">指令，多个指令用"|"分割</param>
    /// <param name="description">描述</param>
    /// <param name="action">执行的操作。</param>
    public void Add(string order, string description, Action action)
    {
        if (action == null)
        {
            throw new ArgumentNullException(nameof(action));
        }

        Task Run()
        {
            action.Invoke();
            return EasyTask.CompletedTask;
        }
        this.Add(order, description, Run);
    }

    /// <summary>
    /// 添加
    /// </summary>
    /// <param name="order">指令，多个指令用"|"分割</param>
    /// <param name="description">描述</param>
    /// <param name="action">执行的异步操作。</param>
    public void Add(string order, string description, Func<Task> action)
    {
        this.Add(order, new ConsoleActionInfo(description, order, action));
    }

    /// <summary>
    /// 添加接收命令参数的操作。
    /// </summary>
    /// <param name="order">指令，多个指令用"|"分割。</param>
    /// <param name="description">描述。</param>
    /// <param name="action">执行的操作，参数不包含指令本身。</param>
    public void Add(string order, string description, Action<string[]> action)
    {
        if (action == null)
        {
            throw new ArgumentNullException(nameof(action));
        }

        Task Run(string[] args)
        {
            action.Invoke(args);
            return EasyTask.CompletedTask;
        }

        this.Add(order, description, Run);
    }

    /// <summary>
    /// 添加接收命令参数的异步操作。
    /// </summary>
    /// <param name="order">指令，多个指令用"|"分割。</param>
    /// <param name="description">描述。</param>
    /// <param name="action">执行的异步操作，参数不包含指令本身。</param>
    public void Add(string order, string description, Func<string[], Task> action)
    {
        this.Add(order, new ConsoleActionInfo(description, order, action));
    }

    /// <summary>
    /// 执行命令行，返回值仅表示是否有这个指令，执行异常获取请使用<see cref="OnException"/>。
    /// </summary>
    /// <param name="order">指令及参数。空白分隔参数，单引号或双引号包围的内容作为一个参数。
    /// 双引号前连续反斜杠按成对保留，剩余的一个用于转义双引号；单引号内的内容按原样保留。
    /// 已注册的完整指令优先匹配，以兼容包含空白的旧指令。</param>
    /// <exception cref="ArgumentNullException"><paramref name="order"/>为 null。</exception>
    /// <exception cref="FormatException">参数中的引号未闭合。</exception>
    public Task<bool> RunAsync(string order)
    {
        if (order == null)
        {
            throw new ArgumentNullException(nameof(order));
        }

        if (this.m_actions.TryGetValue(order, out var actionInfo))
        {
            return this.RunActionAsync(actionInfo, Array.Empty<string>());
        }

        return this.RunAsync(ParseCommandLine(order));
    }

    /// <summary>
    /// 执行启动参数指定的命令，不重新解析或拼接参数。
    /// 返回值仅表示是否有这个指令，执行异常获取请使用<see cref="OnException"/>。
    /// </summary>
    /// <param name="args">第一个元素是指令，其余元素原样传递给操作。可直接传入 Main 的 args。</param>
    /// <returns>找到指令时为 true；参数数组为空或未找到指令时为 false。</returns>
    /// <exception cref="ArgumentNullException"><paramref name="args"/>为 null。</exception>
    /// <exception cref="ArgumentException"><paramref name="args"/>包含 null 元素。</exception>
    public Task<bool> RunAsync(string[] args)
    {
        if (args == null)
        {
            throw new ArgumentNullException(nameof(args));
        }

        foreach (var argument in args)
        {
            if (argument == null)
            {
                throw new ArgumentException(TouchSocket.Core.Strings.ConsoleCommandArgumentNull, nameof(args));
            }
        }

        if (args.Length == 0 || !this.m_actions.TryGetValue(args[0], out var actionInfo))
        {
            return Task.FromResult(false);
        }

        var arguments = args.Length == 1 ? Array.Empty<string>() : new string[args.Length - 1];
        if (arguments.Length > 0)
        {
            Array.Copy(args, 1, arguments, 0, arguments.Length);
        }

        return this.RunActionAsync(actionInfo, arguments);
    }

    /// <summary>
    /// 交互运行。输入流结束时退出；格式错误通过<see cref="OnException"/>报告后继续读取。
    /// </summary>
    public async Task RunCommandLineAsync()
    {
        while (true)
        {
            this.WritePrompt(TouchSocket.Core.Strings.ConsoleCommandPrompt);
            var str = Console.ReadLine();
            if (str == null)
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(str))
            {
                continue;
            }

            Task<bool> runTask;
            try
            {
                runTask = this.RunAsync(str);
            }
            catch (FormatException ex)
            {
                this.ReportException(ex);
                continue;
            }

            if (!await runTask.ConfigureDefaultAwait())
            {
                this.WriteWarning(TouchSocket.Core.Strings.FormatConsoleCommandNotFound(str, this.HelpOrder.Split('|')[0]));
            }
        }
    }

    private void Add(string order, ConsoleActionInfo actionInfo)
    {
        if (order == null)
        {
            throw new ArgumentNullException(nameof(order));
        }

        foreach (var item in order.Split('|'))
        {
            this.m_actions.Add(item, actionInfo);
        }
    }

    private static string[] ParseCommandLine(string commandLine)
    {
        var arguments = new List<string>();
        var argument = new StringBuilder();
        var quote = '\0';
        var started = false;
        for (var i = 0; i < commandLine.Length; i++)
        {
            var character = commandLine[i];
            if (quote != '\'' && character == '\\')
            {
                var start = i;
                while (i < commandLine.Length && commandLine[i] == '\\')
                {
                    i++;
                }

                var count = i - start;
                if (i < commandLine.Length && commandLine[i] == '"')
                {
                    argument.Append('\\', count / 2);
                    if (count % 2 != 0)
                    {
                        argument.Append('"');
                    }
                    else
                    {
                        quote = quote == '"' ? '\0' : '"';
                    }
                }
                else
                {
                    argument.Append('\\', count);
                    i--;
                }

                started = true;
            }
            else if (quote != '\0' && character == quote)
            {
                quote = '\0';
            }
            else if (quote == '\0' && (character == '"' || character == '\''))
            {
                quote = character;
                started = true;
            }
            else if (quote == '\0' && char.IsWhiteSpace(character))
            {
                if (started)
                {
                    arguments.Add(argument.ToString());
                    argument.Clear();
                    started = false;
                }
            }
            else
            {
                argument.Append(character);
                started = true;
            }
        }

        if (quote != '\0')
        {
            throw new FormatException(TouchSocket.Core.Strings.ConsoleCommandUnterminatedQuote);
        }

        if (started)
        {
            arguments.Add(argument.ToString());
        }

        return arguments.ToArray();
    }

    private async Task<bool> RunActionAsync(ConsoleActionInfo actionInfo, string[] args)
    {
        try
        {
            await actionInfo.ActionWithArguments.Invoke(args).ConfigureDefaultAwait();
        }
        catch (Exception ex)
        {
            this.ReportException(ex);
        }

        return true;
    }

    private void ReportException(Exception exception)
    {
        this.WriteError(TouchSocket.Core.Strings.FormatConsoleCommandExecutionFailed(exception.Message));
        this.OnException?.Invoke(exception);
    }

    /// <summary>
    /// 显示所有注册指令
    /// </summary>
    public void ShowAll()
    {
        this.WriteTitle(TouchSocket.Core.Strings.ConsoleAvailableCommandsTitle);
        this.WriteLine();

        var maxOrderLength = this.m_actions.Values.Max(a => a.FullOrder.Length);
        var separator = new string('─', maxOrderLength + 4);

        var distinctActions = new List<string>();
        foreach (var item in this.m_actions)
        {
            if (!distinctActions.Contains(item.Value.FullOrder.ToLower()))
            {
                distinctActions.Add(item.Value.FullOrder.ToLower());

                this.WriteCommand($"  [{item.Value.FullOrder}]");
                var padding = maxOrderLength - item.Value.FullOrder.Length + 2;
                Console.Write(new string(' ', padding));
                this.WriteDescription(item.Value.Description);
                this.WriteLine();
            }
        }

        this.WriteLine();
    }

    /// <summary>
    /// 显示Banner
    /// </summary>
    private void ShowBanner()
    {
        var originalColor = Console.ForegroundColor;

        Console.ForegroundColor = ConsoleColor.Cyan;
        var title = @"

  _______                   _       _____               _          _
 |__   __|                 | |     / ____|             | |        | |
    | |  ___   _   _   ___ | |__  | (___    ___    ___ | | __ ___ | |_
    | | / _ \ | | | | / __|| '_ \  \___ \  / _ \  / __|| |/ // _ \| __|
    | || (_) || |_| || (__ | | | | ____) || (_) || (__ |   <|  __/| |_
    |_| \___/  \__,_| \___||_| |_||_____/  \___/  \___||_|\_\\___| \__|

";
        Console.WriteLine(title);

        Console.ForegroundColor = ConsoleColor.Gray;
        Console.WriteLine(" " + new string('─', 67));

        this.WriteInfo("     Author     : ");
        Console.ForegroundColor = ConsoleColor.White;
        Console.WriteLine(TouchSocketMetadata.Author);

        this.WriteInfo("     Version    : ");
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine(TouchSocketMetadata.Version);

        this.WriteInfo("     Gitee      : ");
        Console.ForegroundColor = ConsoleColor.Blue;
        Console.WriteLine(TouchSocketMetadata.Gitee);

        this.WriteInfo("     Github     : ");
        Console.ForegroundColor = ConsoleColor.Blue;
        Console.WriteLine(TouchSocketMetadata.Github);

        this.WriteInfo("     API        : ");
        Console.ForegroundColor = ConsoleColor.Blue;
        Console.WriteLine(TouchSocketMetadata.Website);

        Console.ForegroundColor = ConsoleColor.Gray;
        Console.WriteLine(" " + new string('─', 67));

        Console.ForegroundColor = originalColor;
        Console.WriteLine();
    }

    /// <summary>
    /// 写入标题
    /// </summary>
    private void WriteTitle(string text)
    {
        var originalColor = Console.ForegroundColor;
        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.WriteLine(text);
        Console.ForegroundColor = originalColor;
    }

    /// <summary>
    /// 写入命令
    /// </summary>
    private void WriteCommand(string text)
    {
        var originalColor = Console.ForegroundColor;
        Console.ForegroundColor = ConsoleColor.Green;
        Console.Write(text);
        Console.ForegroundColor = originalColor;
    }

    /// <summary>
    /// 写入描述
    /// </summary>
    private void WriteDescription(string text)
    {
        var originalColor = Console.ForegroundColor;
        Console.ForegroundColor = ConsoleColor.Gray;
        Console.Write(text);
        Console.ForegroundColor = originalColor;
    }

    /// <summary>
    /// 写入提示
    /// </summary>
    private void WritePrompt(string text)
    {
        var originalColor = Console.ForegroundColor;
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.Write(text);
        Console.ForegroundColor = originalColor;
    }

    /// <summary>
    /// 写入警告
    /// </summary>
    private void WriteWarning(string text)
    {
        var originalColor = Console.ForegroundColor;
        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.WriteLine(text);
        Console.ForegroundColor = originalColor;
    }

    /// <summary>
    /// 写入错误
    /// </summary>
    private void WriteError(string text)
    {
        var originalColor = Console.ForegroundColor;
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine(text);
        Console.ForegroundColor = originalColor;
    }

    /// <summary>
    /// 写入信息
    /// </summary>
    private void WriteInfo(string text)
    {
        var originalColor = Console.ForegroundColor;
        Console.ForegroundColor = ConsoleColor.DarkGray;
        Console.Write(text);
        Console.ForegroundColor = originalColor;
    }

    /// <summary>
    /// 写入空行
    /// </summary>
    private void WriteLine()
    {
        Console.WriteLine();
    }
}
