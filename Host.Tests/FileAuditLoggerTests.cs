namespace Host.Tests;

using System.Text.Json;
using Host.Logging;
using Xunit;

public class FileAuditLoggerTests
{
    [Fact]
    public void Write_CreatesJsonlAndAppendsLines()
    {
        var dir = Path.Combine(Path.GetTempPath(), "audit_test_" + Guid.NewGuid());
        try
        {
            using (var logger = new FileAuditLogger(dir))
            {
                logger.Write(new AuditEvent { EventType = "verify_ok", Result = "ok", ManifestId = "m1" });
                logger.Write(new AuditEvent { EventType = "swap_success", Result = "ok", ManifestId = "m2" });
            }

            var today = $"audit-{DateTime.UtcNow:yyyyMMdd}.jsonl";
            var path = Path.Combine(dir, today);
            Assert.True(File.Exists(path));

            // ファイルクローズの反映を待つ（短時間のリトライ）
            WaitUntilFileReleasable(path, TimeSpan.FromMilliseconds(500));

            var lines = File.ReadAllLines(path);
            Assert.Equal(2, lines.Length);

            var ev1 = JsonSerializer.Deserialize<JsonElement>(lines[0]);
            Assert.Equal("verify_ok", ev1.GetProperty("type").GetString());
            var ev2 = JsonSerializer.Deserialize<JsonElement>(lines[1]);
            Assert.Equal("swap_success", ev2.GetProperty("type").GetString());
        }
        finally
        {
            // ディレクトリ削除前に中のファイルが解放されるまで待つ
            if (Directory.Exists(dir))
            {
                var today = $"audit-{DateTime.UtcNow:yyyyMMdd}.jsonl";
                var path = Path.Combine(dir, today);
                if (File.Exists(path)) WaitUntilFileReleasable(path, TimeSpan.FromMilliseconds(500));
                Directory.Delete(dir, true);
            }
        }
    }

    // OS ロック解除を短時間待つユーティリティ（例外を握りつぶして再試行）
    private static void WaitUntilFileReleasable(string path, TimeSpan timeout)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (sw.Elapsed < timeout)
        {
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    // 追加入力で開ければ十分
                    return;
                }
            }
            catch (IOException)
            {
                Thread.Sleep(20);
            }
            catch (UnauthorizedAccessException)
            {
                Thread.Sleep(20);
            }
        }
    }
}