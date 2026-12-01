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

using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace TouchSocket.Core;

internal static partial class ThrowHelper
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowArgumentNullException(string name)
    {
        throw new ArgumentNullException(Strings.FormatArgumentIsNull(name));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowArgumentNullException(string name, string msg)
    {
        throw new ArgumentNullException(name, msg);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowArgumentNullExceptionIfStringIsNullOrEmpty(string stringValue, string name)
    {
        if (string.IsNullOrEmpty(stringValue))
        {
            throw new ArgumentNullException(Strings.FormatArgumentIsNull(name));
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowArgumentOutOfRangeException_BetweenAnd(string name, long actualValue, long min, long max)
    {
        throw new ArgumentOutOfRangeException(name, Strings.FormatValueBetweenAnd(name, actualValue, min, max));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowArgumentOutOfRangeException_LessThan(string name, long actualValue, long min)
    {
        throw new ArgumentOutOfRangeException(name, Strings.FormatValueLessThan(name, actualValue, min));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowArgumentOutOfRangeException_MoreThan(string name, long actualValue, long max)
    {
        throw new ArgumentOutOfRangeException(name, Strings.FormatValueMoreThan(name, actualValue, max));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowArgumentOutOfRangeException(string paramName)
    {
        throw new ArgumentOutOfRangeException(paramName);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowException(string message)
    {
        throw new Exception(message);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowIfNull<T>(T obj, string objectName) where T : class
    {
        if (obj is null)
        {
            throw new ArgumentNullException(Strings.FormatArgumentIsNull(objectName));
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowIfNull<T>(T obj, string objectName, string msg) where T : class
    {
        if (obj is null)
        {
            throw new ArgumentNullException(msg.Format(objectName));
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowInvalidOperationException(string message)
    {
        throw new InvalidOperationException(message);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowMessageNotFoundException(string tokenString)
    {
        throw new MessageNotFoundException(Strings.FormatMessageNotFound(tokenString));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowMessageRegisteredException(string tokenString)
    {
        throw new MessageRegisteredException(Strings.FormatTokenAlreadyRegistered(tokenString));
    }

    #region NotSupportedException

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static NotSupportedException CreateNotSupportedException(string message)
    {
        return new NotSupportedException(message);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowNotSupportedException(string message)
    {
        throw CreateNotSupportedException(message);
    }

    #endregion NotSupportedException

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowObjectDisposedException(object obj)
    {
        throw new ObjectDisposedException(Strings.FormatObjectDisposed(obj.GetType().FullName, obj.GetHashCode()));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowObjectDisposedException(string objectName)
    {
        throw new ObjectDisposedException(objectName);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowObjectDisposedExceptionIf(IDisposableObject disposableObject)
    {
        if (disposableObject.DisposedValue)
        {
            throw new ObjectDisposedException(Strings.FormatObjectDisposed(disposableObject.GetType().FullName, disposableObject.GetHashCode()));
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowOperationCanceledException()
    {
        throw new OperationCanceledException(Strings.OperationCanceled);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowTimeoutException()
    {
        throw new TimeoutException(Strings.OperationOvertime);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowUnknownErrorException()
    {
        throw new UnknownErrorException();
    }

    #region InvalidEnumArgumentException

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static InvalidEnumArgumentException CreateInvalidEnumArgumentException<TEnum>(TEnum @enum)
        where TEnum : Enum
    {
        return new InvalidEnumArgumentException(Strings.FormatInvalidEnum(@enum.GetType(), @enum));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowInvalidEnumArgumentException<TEnum>(TEnum @enum)
        where TEnum : Enum
    {
        throw CreateInvalidEnumArgumentException(@enum);
    }

    #endregion InvalidEnumArgumentException

    #region Assert

    public static void AssertFalse(bool value, string name)
    {
        if (value)
        {
            throw new Exception(Strings.FormatAssertFalseFailed(name, value));
        }
    }

    public static void AssertTrue(bool value, string name)
    {
        if (value)
        {
            return;
        }

        throw new Exception(Strings.FormatAssertTrueFailed(name, value));
    }

    #endregion Assert
}