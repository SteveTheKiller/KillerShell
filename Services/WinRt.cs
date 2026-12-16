using System;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;

namespace KillerShell.Services
{
    /// <summary>Windows Runtime classes reached by name, so KillerShell needs no SDK package to use them.
    /// The same bridge FileThumbnailHelper uses for Windows' PDF reader.</summary>
    internal static class WinRt
    {
        private static readonly Assembly Runtime = Assembly.Load("System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089");
        private static readonly MethodInfo[] AsTask = [.. Runtime.GetType("System.WindowsRuntimeSystemExtensions", true)!.GetMethods()
            .Where(m => m.Name == "AsTask" && m.GetParameters().Length == 1)];

        /// <summary>A class by its full name, as in Windows.Devices.Radios.Radio.</summary>
        internal static Type Class(string name)
            => Type.GetType(string.Format(CultureInfo.InvariantCulture, "{0}, {1}, ContentType=WindowsRuntime", name, name.Substring(0, name.LastIndexOf('.'))), true)!;

        /// <summary>Waits for an operation and gives its result, at most <paramref name="seconds"/> long.</summary>
        internal static object? Wait(object operation, int seconds = 30)
        {
            var kind = operation.GetType().GetInterfaces().First(face => face.IsGenericType && face.Name == "IAsyncOperation`1");
            var task = (Task)AsTask.Single(m => m.IsGenericMethod && m.GetParameters()[0].ParameterType.Name == "IAsyncOperation`1")
                .MakeGenericMethod(kind.GetGenericArguments()[0]).Invoke(null, [operation])!;
            if (!task.Wait(TimeSpan.FromSeconds(seconds))) throw new TimeoutException();
            return task.GetType().GetProperty("Result")!.GetValue(task);
        }

        internal static object? Call(object target, string method, params object?[] arguments)
            => target.GetType().GetMethods().First(m => m.Name == method && m.GetParameters().Length == arguments.Length).Invoke(target, arguments);

        internal static object? Static(Type type, string method, params object?[] arguments)
            => type.GetMethods(BindingFlags.Public | BindingFlags.Static).First(m => m.Name == method && m.GetParameters().Length == arguments.Length).Invoke(null, arguments);

        internal static object? Get(object target, string property) => target.GetType().GetProperty(property)!.GetValue(target);

        /// <summary>An enum value by its number, for a method that takes one.</summary>
        internal static object Enum(Type type, string method, int index, int value)
            => System.Enum.ToObject(type.GetMethods().First(m => m.Name == method).GetParameters()[index].ParameterType, value);
    }
}
