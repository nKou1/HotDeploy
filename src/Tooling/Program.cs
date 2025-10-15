using System.Security.Cryptography;
using System.Text.Json;

static int Usage()
{
    Console.WriteLine("""
Usage:
  # 鍵生成（kid と保存パスを指定）
  dotnet run --project src/Tooling/Tooling.csproj -- keygen <kid> <privatePem> <publicPem>

  # 署名（DLL→manifest を sha256 & 署名で更新）
  dotnet run --project src/Tooling/Tooling.csproj -- sign <dll> <manifest.json> [kid] [privatePem]

例:
  dotnet run --project src/Tooling/Tooling.csproj -- keygen demo-ecdsa-p256-1 keys/demo/private.pem truststore/demo-ecdsa-p256-1.pem
  dotnet run --project src/Tooling/Tooling.csproj -- sign src/Plugins/Sample.US/bin/Release/net8.0/Sample.US.dll manifests/sample.us.json demo-ecdsa-p256-1 keys/demo/private.pem
""");
    return 1;
}

if (args.Length == 0) Environment.Exit(Usage());

switch (args[0])
{
    case "keygen":
    {
        if (args.Length < 4) Environment.Exit(Usage());
        var kid = args[1];
        var privPath = args[2];
        var pubPath  = args[3];

        Directory.CreateDirectory(Path.GetDirectoryName(privPath)!);
        Directory.CreateDirectory(Path.GetDirectoryName(pubPath)!);

        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        string privPem = ToPem("PRIVATE KEY", ecdsa.ExportPkcs8PrivateKey());               // PKCS#8
        string pubPem  = ToPem("PUBLIC KEY",  ecdsa.ExportSubjectPublicKeyInfo());          // SubjectPublicKeyInfo

        File.WriteAllText(privPath, privPem);
        File.WriteAllText(pubPath,  pubPem);

        Console.WriteLine($"[keygen] kid={kid}");
        Console.WriteLine($"  Wrote private: {privPath}");
        Console.WriteLine($"  Wrote public : {pubPath}");
        Console.WriteLine("  ※ truststore 側のファイル名は kid と一致させてください（例: truststore/<kid>.pem）");
        return 0;
    }

    case "sign":
    {
        if (args.Length < 3) Environment.Exit(Usage());
        var dll          = args[1];
        var manifestPath = args[2];
        var kid          = args.Length > 3 ? args[3] : "demo-ecdsa-p256-1";
        var pemPath      = args.Length > 4 ? args[4] : "keys/demo/private.pem";

        if (!File.Exists(dll))
            throw new FileNotFoundException($"DLL not found: {dll}");
        if (!File.Exists(pemPath))
            throw new FileNotFoundException($"Private key not found: {pemPath}");

        var bytes = File.ReadAllBytes(dll);
        var sha   = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

        string pem = File.ReadAllText(pemPath);
        using var ecdsa = ECDsa.Create();
        try
        {
            ecdsa.ImportFromPem(pem);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[sign] Failed to import PEM private key: {ex.Message}");
            Console.Error.WriteLine("  → PKCS#8 (BEGIN PRIVATE KEY) のPEMであることを確認してください。");
            return 2;
        }

        var sig = ecdsa.SignData(bytes, HashAlgorithmName.SHA256);
        var b64 = Convert.ToBase64String(sig);

        JsonDocument? doc = File.Exists(manifestPath) ? JsonDocument.Parse(File.ReadAllText(manifestPath)) : null;
        using var ms = new MemoryStream();
        using (var jw = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = true }))
        {
            if (doc is not null && doc.RootElement.ValueKind == JsonValueKind.Object)
            {
                jw.WriteStartObject();
                foreach (var p in doc.RootElement.EnumerateObject())
                {
                    if (p.NameEquals("sha256") || p.NameEquals("sig") || p.NameEquals("kid"))
                        continue;
                    p.WriteTo(jw);
                }
            }
            else
            {
                jw.WriteStartObject();
                jw.WriteString("id", "Sample.Unknown");
                jw.WriteString("iface", "IPriceProvider:v1");
                jw.WriteString("version", "1.0.0");
                jw.WriteString("assembly", dll);
                jw.WriteString("type", "UNKNOWN");
                jw.WriteString("country", "US");
                jw.WriteStartObject("config"); jw.WriteEndObject();
                jw.WriteStartArray("capabilities"); jw.WriteEndArray();
            }

            jw.WriteString("sha256", "sha256:" + sha);
            jw.WriteString("sig", b64);
            jw.WriteString("kid", kid);
            jw.WriteEndObject();
        }

        File.WriteAllBytes(manifestPath, ms.ToArray());
        Console.WriteLine($"[sign] Updated {manifestPath}");
        Console.WriteLine($"  sha256={sha}");
        Console.WriteLine($"  kid   ={kid}");
        Console.WriteLine($"  sigLen={b64.Length}");
        return 0;
    }

    default:
        Environment.Exit(Usage());
        return 1;
}

static string ToPem(string label, byte[] der)
{
    var b64 = Convert.ToBase64String(der);
    // 64文字改行でラップ
    var lines = new List<string>();
    for (int i = 0; i < b64.Length; i += 64)
        lines.Add(b64.Substring(i, Math.Min(64, b64.Length - i)));

    return $"-----BEGIN {label}-----\n{string.Join("\n", lines)}\n-----END {label}-----\n";
}
