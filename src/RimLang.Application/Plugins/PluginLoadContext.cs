using System.Reflection;
using System.Runtime.Loader;
using RimLang.Application.Files;
using RimLang.PluginSdk;

namespace RimLang.Application.Plugins;

internal sealed class PluginLoadContext(string assemblyPath) : AssemblyLoadContext(isCollectible: true)
{
    private static readonly Assembly Sdk = typeof(IRimLangOperation).Assembly;
    private static readonly AssemblyName SdkName = Sdk.GetName();
    private readonly AssemblyDependencyResolver _resolver = new(assemblyPath);
    private readonly string _directory = Path.GetDirectoryName(assemblyPath)!;

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        if (string.Equals(assemblyName.Name, SdkName.Name, StringComparison.OrdinalIgnoreCase))
        {
            if (assemblyName.Version is { } required && SdkName.Version is { } provided &&
                (required.Major != provided.Major || required > provided))
                throw new FileLoadException($"Сборка требует RimLang.PluginSdk {required}. Доступна версия {provided}.");
            return Sdk;
        }

        if (_resolver.ResolveAssemblyToPath(assemblyName) is not { } path)
            return null;
        LocalPathPicker.RequireFileWithin(_directory, path);
        return LoadFromAssemblyPath(path);
    }

    protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
    {
        if (_resolver.ResolveUnmanagedDllToPath(unmanagedDllName) is not { } path)
            return IntPtr.Zero;
        LocalPathPicker.RequireFileWithin(_directory, path);
        return LoadUnmanagedDllFromPath(path);
    }
}
