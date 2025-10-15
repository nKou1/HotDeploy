
using System.Runtime.Loader;
using System.Text.Json;
using System.Security.Cryptography;
using Abstractions;
using Host.Logging;
using System.Diagnostics;

record Manifest(
    string id,
    string iface,
    string version,
    string assembly,
    string type,
    string sha256,
    string sig,
    string kid,
    string[] capabilities,
    string country,
    JsonElement config);

sealed class CollectibleAlc : AssemblyLoadContext
{
    public CollectibleAlc(string name) : base(name, isCollectible: true) {}
}

sealed class Slot<T>
{
    public CollectibleAlc Alc { get; }
    public T Inst { get; }

    public Slot(CollectibleAlc alc, T inst)
    {
        Alc = alc;
        Inst = inst;
    }
}


sealed class SwapHub<T>
{
    private volatile Slot<T>? _current;
    private readonly object _gate = new();

    public T Current => _current!.Inst;

    public void Swap(Slot<T> next)
    {
        lock (_gate)
        {
            var prev = _current;
            _current = next;
            if (prev is not null) _ = UnloadLater(prev);
        }
    }

    private static async Task UnloadLater(Slot<T> s)
    {
        await Task.Delay(300);
        s.Alc.Unload();
    }
}

static class Verifier
{
    public static bool Verify(Manifest m, byte[] bytes, IAuditLogger? audit = null) // 監査ロガー任意受け
    {
        try
        {
            // SHA-256 check (accept plain hex or 'sha256:<hex>')
            if (!string.IsNullOrWhiteSpace(m.sha256))
            {
                var sha = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
                var expected = m.sha256.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)
                    ? m.sha256[7..]
                    : m.sha256;
                if (!string.Equals(expected, sha, StringComparison.OrdinalIgnoreCase))
                {
                    Console.WriteLine($"[Verifier] Hash mismatch exp={expected} got={sha}");
                    audit?.Write(new AuditEvent {
                        EventType = "verify_failed", Result = "fail", Reason = "hash_mismatch",
                        ManifestId = m.id, Kid = m.kid, Sha256 = m.sha256
                    });
                    return false;
                }
            }

            // ECDSA-P256 detached signature (base64 DER)
            if (!string.IsNullOrWhiteSpace(m.sig))
            {
                var trustPath = Path.Combine(AppContext.BaseDirectory, "truststore", m.kid + ".pem");
                if (!File.Exists(trustPath))
                {
                    var alt = Path.Combine("truststore", m.kid + ".pem");
                    trustPath = File.Exists(alt) ? alt : trustPath;
                }
                if (!File.Exists(trustPath))
                {
                    Console.WriteLine($"[Verifier] Public key not found for kid={m.kid}");
                    audit?.Write(new AuditEvent {
                        EventType = "verify_failed", Result = "fail", Reason = "pubkey_not_found",
                        ManifestId = m.id, Kid = m.kid, Sha256 = m.sha256
                    });
                    return false;
                }
                using var ecdsa = ECDsa.Create();
                ecdsa.ImportFromPem(File.ReadAllText(trustPath));
                var sig = Convert.FromBase64String(m.sig);
                if (!ecdsa.VerifyData(bytes, sig, HashAlgorithmName.SHA256))
                {
                    Console.WriteLine("[Verifier] Signature verification failed.");
                    audit?.Write(new AuditEvent {
                        EventType = "verify_failed", Result = "fail", Reason = "sig_invalid",
                        ManifestId = m.id, Kid = m.kid, Sha256 = m.sha256
                    });
                    return false;
                }
            }

            Console.WriteLine($"[Verifier] OK id={m.id} iface={m.iface} version={m.version}");
            audit?.Write(new AuditEvent {
                EventType = "verify_ok", Result = "ok",
                ManifestId = m.id, Kid = m.kid, Sha256 = m.sha256
            });
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine("[Verifier] Exception: " + ex.Message);
            audit?.Write(new AuditEvent {
                EventType = "verify_failed", Result = "fail", Reason = "exception:" + ex.GetType().Name,
                ManifestId = m.id, Kid = m.kid, Sha256 = m.sha256
            });
            return false;
        }
    }
}

static class Loader
{
    public static (CollectibleAlc alc, T inst) Load<T>(Manifest m, IAuditLogger? audit = null) // 引数追加
    {
        if (!File.Exists(m.assembly))
            throw new FileNotFoundException($"Assembly not found: {m.assembly}");

        var bytes = File.ReadAllBytes(m.assembly);
        if (!Verifier.Verify(m, bytes, audit))
            throw new InvalidOperationException("Verification failed.");

        var alc = new CollectibleAlc(m.id);
        using var ms = new MemoryStream(bytes);
        var asm = alc.LoadFromStream(ms);

        var t = asm.GetType(m.type, throwOnError: true)!;
        if (!typeof(T).IsAssignableFrom(t))
            throw new InvalidOperationException($"Type {m.type} does not implement {typeof(T).FullName}");

        object? inst;
        var ctor = t.GetConstructors().OrderByDescending(c => c.GetParameters().Length).FirstOrDefault();
        if (ctor is not null && ctor.GetParameters().Length == 1 && ctor.GetParameters()[0].ParameterType == typeof(JsonElement))
            inst = Activator.CreateInstance(t, m.config);
        else
            inst = Activator.CreateInstance(t);

        return (alc, (T)inst!);
    }
}

class Program
{
    static async Task<int> Main(string[] args)
    {
        if (args.Length == 0)
        {
            Console.WriteLine("Usage: Host <manifest.json>");
            Console.WriteLine("Example: dotnet run --project src/Host/Host.csproj -- manifests/sample.us.json");
            return 1;
        }

        var hub = new SwapHub<IPriceProvider>();
        using var audit = new FileAuditLogger();
        await LoadAndSwap(hub, args[0], audit, source: "cli");

        Console.WriteLine("[Host] Ready. Commands: 'quote <sku>' | 'swap <manifest.json>' | 'exit'");
        string? line;
        while ((line = Console.ReadLine()) is not null)
        {
            var parts = line.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) continue;
            if (parts[0].Equals("exit", StringComparison.OrdinalIgnoreCase)) break;

            if (parts[0].Equals("quote", StringComparison.OrdinalIgnoreCase))
            {
                var sku = parts.Length > 1 ? parts[1] : "FIB-001";
                var p = hub.Current;
                var price = p.Quote(sku);
                Console.WriteLine($"[Quote] {sku} -> {price} ({p.GetType().FullName})");
            }
            else if (parts[0].Equals("swap", StringComparison.OrdinalIgnoreCase))
            {
                if (parts.Length < 2) { Console.WriteLine("Usage: swap <manifest.json>"); continue; }
                await LoadAndSwap(hub, parts[1], audit, source: "cli");
            }
        }

        return 0;
    }

    static async Task LoadAndSwap(SwapHub<IPriceProvider> hub, string manifestPath, IAuditLogger audit, string source)
    {
        var m = JsonSerializer.Deserialize<Manifest>(await File.ReadAllTextAsync(manifestPath))!;
        var oldName = (hub?.GetType() != null && GetCurrentSafe(hub) is IPriceProvider cur) ? cur.GetType().FullName : null;

        // swap_attempt
        audit.Write(new AuditEvent
        {
            EventType = "swap_attempt",
            Source = source,
            ManifestId = m.id,
            Kid = m.kid,
            Sha256 = m.sha256,
            OldProvider = oldName
        });

        var start = Stopwatch.GetTimestamp();
        try
        {
            var (alc, inst) = Loader.Load<IPriceProvider>(m, audit); // audit を渡す
            if (!inst.SelfTest())
            {
                Console.WriteLine("[HealthCheck] FAILED. Swap aborted.");
                alc.Unload();
                audit.Write(new AuditEvent
                {
                    EventType = "swap_failed",
                    Result = "fail",
                    Reason = "selftest_failed",
                    ManifestId = m.id,
                    Kid = m.kid,
                    Sha256 = m.sha256,
                    DurationMs = (int)Stopwatch.GetElapsedTime(start).TotalMilliseconds,
                    Source = source
                });
                return;
            }

            hub.Swap(new Slot<IPriceProvider>(alc, inst));
            Console.WriteLine($"[Swap] Active provider: {inst.GetType().FullName} ({m.country})");

            audit.Write(new AuditEvent
            {
                EventType = "swap_success",
                Result = "ok",
                ManifestId = m.id,
                Kid = m.kid,
                Sha256 = m.sha256,
                OldProvider = oldName,
                NewProvider = inst.GetType().FullName,
                DurationMs = (int)Stopwatch.GetElapsedTime(start).TotalMilliseconds,
                Source = source
            });
        }
        catch (Exception ex)
        {
            audit.Write(new AuditEvent
            {
                EventType = "swap_failed",
                Result = "fail",
                Reason = ex.Message,
                ManifestId = m.id,
                Kid = m.kid,
                Sha256 = m.sha256,
                DurationMs = (int)Stopwatch.GetElapsedTime(start).TotalMilliseconds,
                Source = source
            });
            throw;
        }
    }

    // 現在のプロバイダ取得を安全化（未初期化時に例外しないように）
    static IPriceProvider? GetCurrentSafe(SwapHub<IPriceProvider> hub)
    {
        try { return hub.Current; } catch { return null; }
    }
}
