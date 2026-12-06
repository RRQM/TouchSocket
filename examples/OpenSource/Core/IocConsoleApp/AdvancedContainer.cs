//------------------------------------------------------------------------------
//  此代码版权（除特别声明或在XREF结尾的命名空间的代码）归作者本人若汝棋茗所有
//  源代码使用协议遵循本仓库的开源协议及附加协议,若本仓库没有设置，则按MIT开源协议授权
//  CSDN博客：https://blog.csdn.net/qq_40374647
//  哔哩哔哩视频：https://space.bilibili.com/94253567
//  Gitee源代码仓库：https://gitee.com/RRQM_Home
//  Github源代码仓库：https://github.com/RRQM
//  API首页：https://touchsocket.net/
//  交流QQ群：234762506
//  感谢您的下载和使用
//------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using TouchSocket.Core;

namespace IocConsoleApp;

internal static class AdvancedContainer
{
    public static void Run()
    {
        UseServiceCollection();
        UseServiceCollectionWithConfig();
        InterfaceMapping();
        GenericTypeRegistration();
    }

    private static void UseServiceCollection()
    {
        #region IOC使用AspNetCoreContainer
        var services = new ServiceCollection();
        services.AddSingleton<MyClass1>();
        services.AddSingleton<MyClass2>();
        using var provider = services.BuildServiceProvider();
        var myClass1 = provider.GetRequiredService<MyClass1>();
        var myClass2 = provider.GetRequiredService<MyClass2>();
        Console.WriteLine($"ServiceCollection: {ReferenceEquals(myClass1, myClass2.MyClass1)}");
        #endregion
    }

    private static void UseServiceCollectionWithConfig()
    {
        #region IOC配置中使用ServiceCollection
        var services = new ServiceCollection();
        services.AddSingleton<MyClass1>();
        using var config = new TouchSocketConfig().SetServiceCollection(services);
        #endregion
        Console.WriteLine("UseServiceCollectionWithConfig completed");
    }

    private static void InterfaceMapping()
    {
        #region IOC接口映射注册
        var services = new ServiceCollection();
        services.AddSingleton<IMyService, MyServiceImpl>();
        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<IMyService>().DoSomething();
        #endregion
    }

    private static void GenericTypeRegistration()
    {
        #region IOC泛型类型注册
        var services = new ServiceCollection();
        services.AddTransient(typeof(IRepository<>), typeof(Repository<>));
        using var provider = services.BuildServiceProvider();
        var userRepo = provider.GetRequiredService<IRepository<User>>();
        var productRepo = provider.GetRequiredService<IRepository<Product>>();
        userRepo.Save(new User { Name = "Alice" });
        productRepo.Save(new Product { Name = "Book" });
        #endregion
    }
}

#region IOC高级示例类型定义
internal interface IMyService { void DoSomething(); }
internal class MyServiceImpl : IMyService
{
    public void DoSomething() => Console.WriteLine("MyServiceImpl.DoSomething");
}
internal interface IRepository<T> { void Save(T entity); }
internal class Repository<T> : IRepository<T>
{
    public void Save(T entity) => Console.WriteLine($"Saving {typeof(T).Name}: {entity}");
}
internal class User
{
    public string Name { get; set; } = string.Empty;
    public override string ToString() => this.Name;
}
internal class Product
{
    public string Name { get; set; } = string.Empty;
    public override string ToString() => this.Name;
}
#endregion
