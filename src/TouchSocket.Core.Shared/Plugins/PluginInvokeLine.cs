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

internal sealed class PluginInvokeLine
{
    private PluginEntity[] m_pluginEntities = Array.Empty<PluginEntity>();
    private int m_fromIocCount;

    public int FromIocCount => this.m_fromIocCount;

    public void Add(PluginEntity pluginEntity)
    {
        if (pluginEntity.FromIoc)
        {
            this.m_fromIocCount++;
        }
        // 调用方持有锁；只分配最终长度的数组，发布后不再修改快照。
        var current = this.m_pluginEntities;
        var entities = new PluginEntity[current.Length + 1];
        Array.Copy(current, entities, current.Length);
        entities[current.Length] = pluginEntity;
        Volatile.Write(ref this.m_pluginEntities, entities);
    }

    public PluginEntity[] GetPluginEntities()
    {
        return Volatile.Read(ref this.m_pluginEntities);
    }

    public void Remove(IPlugin plugin)
    {
        var entities = this.m_pluginEntities;
        for (var i = 0; i < entities.Length; i++)
        {
            var item = entities[i];
            if (!item.IsDelegate && !item.FromIoc && ReferenceEquals(item.Plugin, plugin))
            {
                this.RemoveAt(entities, i);
                return;
            }
        }
    }

    internal void Remove(Delegate func)
    {
        var entities = this.m_pluginEntities;
        for (var i = 0; i < entities.Length; i++)
        {
            var item = entities[i];
            if (item.IsDelegate && item.SourceDelegate == func)
            {
                this.RemoveAt(entities, i);
                return;
            }
        }
    }

    private void RemoveAt(PluginEntity[] current, int index)
    {
        var entities = current.Length == 1 ? Array.Empty<PluginEntity>() : new PluginEntity[current.Length - 1];
        Array.Copy(current, 0, entities, 0, index);
        Array.Copy(current, index + 1, entities, index, current.Length - index - 1);
        Volatile.Write(ref this.m_pluginEntities, entities);
    }
}
