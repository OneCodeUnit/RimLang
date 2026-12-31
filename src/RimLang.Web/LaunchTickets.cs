using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;

namespace RimLang.Web;

internal sealed class LaunchTickets : IDisposable
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);
    private const int MaxPending = 32;
    private readonly Dictionary<string, Pending> _pending = new(StringComparer.Ordinal);
    private Timer? _timer;
    private bool _disposed;

    private sealed record Pending(DateTimeOffset Expires, DirectoryInfo? Directory);

    public Uri Issue(Uri address, bool browserFile)
    {
        string ticket = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        Uri launch = new UriBuilder(address) { Path = "/launch", Fragment = ticket }.Uri;
        lock (_pending)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            RemoveExpired();
            if (_pending.Count >= MaxPending)
                Remove(_pending.MinBy(entry => entry.Value.Expires).Key);

            DirectoryInfo? directory = null;
            if (browserFile)
            {
                directory = Directory.CreateTempSubdirectory("RimLang-login-");
                try
                {
                    launch = WritePage(directory, launch);
                    _timer ??= new Timer(_ => RemoveExpired(), null, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10));
                }
                catch
                {
                    DeletePage(directory);
                    throw;
                }
            }

            _pending.Add(ticket, new Pending(DateTimeOffset.UtcNow + Lifetime, directory));
            return launch;
        }
    }

    private static Uri WritePage(DirectoryInfo directory, Uri launch)
    {
        string path = Path.Combine(directory.FullName, "login.html");
        using var writer = new StreamWriter(CreatePage(path));
        writer.Write($"""
            <!doctype html><meta charset="utf-8"><meta name="referrer" content="no-referrer">
            <title>Вход в RimLang</title>
            <script>location.replace("{launch.AbsoluteUri}")</script>
            """);
        return new Uri(path);
    }

    private static FileStream CreatePage(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            using var identity = WindowsIdentity.GetCurrent();
            var security = new FileSecurity();
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            security.AddAccessRule(new FileSystemAccessRule(identity.User!, FileSystemRights.FullControl, AccessControlType.Allow));
            return new FileInfo(path).Create(FileMode.CreateNew, FileSystemRights.Write, FileShare.None,
                4096, FileOptions.None, security);
        }

        return new FileStream(path, new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None,
            UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite
        });
    }

    public bool TryConsume(string ticket)
    {
        lock (_pending)
            return Remove(ticket) is { } pending && pending.Expires > DateTimeOffset.UtcNow;
    }

    private void RemoveExpired()
    {
        lock (_pending)
        {
            DateTimeOffset now = DateTimeOffset.UtcNow;
            foreach (var expired in _pending.Where(entry => entry.Value.Expires <= now).ToArray())
                Remove(expired.Key);
        }
    }

    private Pending? Remove(string ticket)
    {
        if (!_pending.Remove(ticket, out Pending? pending))
            return null;
        if (pending.Directory is { } directory)
            DeletePage(directory);
        return pending;
    }

    private static void DeletePage(DirectoryInfo directory)
    {
        try
        {
            File.Delete(Path.Combine(directory.FullName, "login.html"));
            directory.Delete();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Даже если браузер удерживает файл, код уже недействителен.
        }
    }

    public void Dispose()
    {
        lock (_pending)
        {
            _disposed = true;
            _timer?.Dispose();
            foreach (string ticket in _pending.Keys.ToArray())
                Remove(ticket);
        }
    }
}
