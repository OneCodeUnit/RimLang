using System.Runtime.InteropServices;

namespace RimLang.Application.Files;

internal static class UnixFileType
{
    // Получаем тип без открытия файла и без перехода по ссылке.
    private const int TypeMask = 0xF000;
    private const int Regular = 0x8000;

    public static bool IsRegular(string path)
    {
        if (OperatingSystem.IsLinux())
        {
            const int currentDirectory = -100, noFollow = 0x100, requestType = 1;
            return Statx(currentDirectory, path, noFollow, requestType, out LinuxStat info) == 0 &&
                (info.Mask & requestType) != 0 && (info.Mode & TypeMask) == Regular;
        }

        if (OperatingSystem.IsMacOS())
        {
            int result = RuntimeInformation.ProcessArchitecture == Architecture.X64
                ? LStatIntel(path, out DarwinStat info)
                : LStat(path, out info);
            return result == 0 && (info.Mode & TypeMask) == Regular;
        }

        return false;
    }

    // Полный размер буферов системных структур, читаем только нужные поля.
    [StructLayout(LayoutKind.Explicit, Size = 256)]
    private struct LinuxStat
    {
        [FieldOffset(0)] public uint Mask;
        [FieldOffset(28)] public ushort Mode;
    }

    [StructLayout(LayoutKind.Explicit, Size = 144)]
    private struct DarwinStat
    {
        [FieldOffset(4)] public ushort Mode;
    }

    [DllImport("libc", EntryPoint = "statx")]
    private static extern int Statx(int directory, string path, int flags, uint mask, out LinuxStat info);

    [DllImport("libc", EntryPoint = "lstat")]
    private static extern int LStat(string path, out DarwinStat info);

    [DllImport("libc", EntryPoint = "lstat$INODE64")]
    private static extern int LStatIntel(string path, out DarwinStat info);
}
