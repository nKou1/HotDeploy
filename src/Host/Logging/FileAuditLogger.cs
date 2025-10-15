using System.Text;
using System.Text.Json;
using System.Security.Cryptography;

namespace Host.Logging;

public sealed class FileAuditLogger : IAuditLogger, IDisposable
{
    private readonly string _directory;
    private readonly object _lock = new();
    private StreamWriter? _writer;
    private string _currentPath = "";
    private Mutex? _crossProcessMutex;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = null,
        WriteIndented = false
    };

    public FileAuditLogger(string? directory = null)
    {
        _directory = directory ?? Path.Combine(AppContext.BaseDirectory, "logs");
        Directory.CreateDirectory(_directory);
        RollIfNeeded(DateTime.UtcNow);
    }

    public void Write(AuditEvent ev)
    {
        var now = DateTime.UtcNow;
        lock (_lock)
        {
            RollIfNeeded(now);
            // Acquire cross-process mutex to ensure atomic append across processes
            _crossProcessMutex!.WaitOne();
            try
            {
                var toWrite = new AuditEvent
                {
                    TimestampUtc = new DateTimeOffset(now),
                    EventType = ev.EventType,
                    ManifestId = ev.ManifestId,
                    Kid = ev.Kid,
                    Sha256 = ev.Sha256,
                    Result = ev.Result,
                    Reason = ev.Reason,
                    OldProvider = ev.OldProvider,
                    NewProvider = ev.NewProvider,
                    DurationMs = ev.DurationMs,
                    Source = ev.Source
                };
                string line = JsonSerializer.Serialize(toWrite, JsonOptions);
                _writer!.WriteLine(line);
                _writer!.Flush(); // 最小実装。性能要件次第でバッファリング/チャネル化
            }
            finally
            {
                _crossProcessMutex!.ReleaseMutex();
            }
        }
    }

    private void RollIfNeeded(DateTime utcNow)
    {
        string fileName = $"audit-{utcNow:yyyyMMdd}.jsonl";
        string path = Path.Combine(_directory, fileName);
        if (path != _currentPath)
        {
            // Close previous writer and mutex
            _writer?.Dispose();
            _crossProcessMutex?.Dispose();

            // Open stream allowing concurrent open by other writers/readers
            var fs = new FileStream(
                path,
                FileMode.Append,
                FileAccess.Write,
                FileShare.ReadWrite); // allow other writers/readers to open

            _writer = new StreamWriter(fs, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
            {
                AutoFlush = false
            };

            // Create a per-file named mutex for cross-process serialization
            _crossProcessMutex = CreateNamedMutexForPath(path);

            _currentPath = path;
        }
    }

    private static Mutex CreateNamedMutexForPath(string path)
    {
        // Create a stable OS-wide name from the full path
        // Use SHA256 to keep name length reasonable
        var full = Path.GetFullPath(path).ToUpperInvariant();
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(full)));
        var name = $"Global\\Host_Audit_{hash}";
        // Ensure created/opened without throwing if already exists
        return new Mutex(false, name);
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _writer?.Dispose();
            _writer = null;
            _crossProcessMutex?.Dispose();
            _crossProcessMutex = null;
            _currentPath = "";
        }
    }
}