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
using System.Reflection;

namespace IocConsoleApp;

/// <summary>使用微软 DI 展示构造函数注入及各类服务生命周期。</summary>
internal static class NormalContainer
{
    public static void Run()
    {
        ConstructorInject();
        SingletonLifetime();
        TransientLifetime();
        ScopedLifetime();
        RegisterWithKey();
        RegisterWithFactory();
    }

    private static void ConstructorInject()
    {
        #region IOC构造函数注入
        var services = new ServiceCollection();
        services.AddSingleton<MyClass1>();
        services.AddSingleton<MyClass2>();
        using var provider = services.BuildServiceProvider();
        var myClass1 = provider.GetRequiredService<MyClass1>();
        var myClass2 = provider.GetRequiredService<MyClass2>();
        Console.WriteLine($"Constructor: {ReferenceEquals(myClass1, myClass2.MyClass1)}"); // True
        #endregion
        Console.WriteLine(MethodBase.GetCurrentMethod()!.Name);
    }

    private static void SingletonLifetime()
    {
        #region IOC单例生命周期
        var services = new ServiceCollection();
        services.AddSingleton<MyClass1>();
        using var provider = services.BuildServiceProvider();
        var instance1 = provider.GetRequiredService<MyClass1>();
        var instance2 = provider.GetRequiredService<MyClass1>();
        Console.WriteLine($"Singleton: {ReferenceEquals(instance1, instance2)}"); // True
        #endregion
    }

    private static void TransientLifetime()
    {
        #region IOC瞬态生命周期
        var services = new ServiceCollection();
        services.AddTransient<MyClass1>();
        using var provider = services.BuildServiceProvider();
        var instance1 = provider.GetRequiredService<MyClass1>();
        var instance2 = provider.GetRequiredService<MyClass1>();
        Console.WriteLine($"Transient: {ReferenceEquals(instance1, instance2)}"); // False
        #endregion
    }

    private static void ScopedLifetime()
    {
        #region IOC作用域生命周期
        var services = new ServiceCollection();
        services.AddScoped<MyClass1>();
        using var provider = services.BuildServiceProvider(validateScopes: true);
        using (var scope = provider.CreateScope())
        {
            var instance1 = scope.ServiceProvider.GetRequiredService<MyClass1>();
            var instance2 = scope.ServiceProvider.GetRequiredService<MyClass1>();
            Console.WriteLine($"Scoped (same scope): {ReferenceEquals(instance1, instance2)}"); // True
        }
        using (var scope1 = provider.CreateScope())
        using (var scope2 = provider.CreateScope())
        {
            var instance1 = scope1.ServiceProvider.GetRequiredService<MyClass1>();
            var instance2 = scope2.ServiceProvider.GetRequiredService<MyClass1>();
            Console.WriteLine($"Scoped (different scopes): {ReferenceEquals(instance1, instance2)}"); // False
        }
        #endregion
    }

    private static void RegisterWithKey()
    {
        #region IOC使用Key注册
        var services = new ServiceCollection();
        services.AddSingleton<MyClass1>();
        services.AddKeyedSingleton<MyClass1>("specialKey");
        using var provider = services.BuildServiceProvider();
        var defaultInstance = provider.GetRequiredService<MyClass1>();
        var keyedInstance = provider.GetRequiredKeyedService<MyClass1>("specialKey");
        Console.WriteLine($"Keyed: {ReferenceEquals(defaultInstance, keyedInstance)}"); // False
        #endregion
    }

    private static void RegisterWithFactory()
    {
        #region IOC使用工厂方法注册
        var services = new ServiceCollection();
        services.AddSingleton(_ =>
        {
            Console.WriteLine("Creating MyClass1 using factory");
            return new MyClass1();
        });
        using var provider = services.BuildServiceProvider();
        var instance = provider.GetRequiredService<MyClass1>();
        #endregion
    }
}

#region IOC定义类型
internal class MyClass1 { }
internal class MyClass2
{
    public MyClass2(MyClass1 myClass1) => this.MyClass1 = myClass1;
    public MyClass1 MyClass1 { get; }
}
#endregion
