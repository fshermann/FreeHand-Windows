using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace Freehand.Windows.Core;

public sealed record Reply(string Text, string? SessionId);
public interface IHarness
{
    Task<Reply> SendAsync(string folder, string? sessionId, string prompt);
}

public sealed class WslHarness : IHarness
{
    public static ProcessStartInfo Command(string folder, string? sessionId)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "wsl.exe"))
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8
        };
        // The shell fragment is constant. Paths and session IDs are arguments, and prompt text only goes to stdin.
        foreach (var arg in new[] { "--cd", folder, "--exec", "bash", "-lc",
            "export PATH=$HOME/.local/bin:$PATH; exec freehand \"$@\"", "freehand", "--json", "-p", "-" })
            start.ArgumentList.Add(arg);
        if (sessionId != null) { start.ArgumentList.Add("--resume"); start.ArgumentList.Add(sessionId); }
        return start;
    }

    public async Task<Reply> SendAsync(string folder, string? sessionId, string prompt)
    {
        using var process = Process.Start(Command(folder, sessionId)) ?? throw new IOException("Could not start WSL.");
        // Activity on stderr can be large and may contain private tool output. Drain it, don't store it.
        var errors = process.StandardError.BaseStream.CopyToAsync(Stream.Null);
        var result = ReadResult(process.StandardOutput);
        try { await process.StandardInput.WriteAsync(prompt); }
        finally { process.StandardInput.Close(); }
        await Task.WhenAll(process.WaitForExitAsync(), errors);
        var (reply, failed) = await result;
        if (reply == null) throw new IOException("No reply from Freehand. Check WSL, freehand --version, and login.");
        if (failed || process.ExitCode != 0) throw new IOException(reply.Text);
        return reply;
    }

    public static async Task<(Reply?, bool)> ReadResult(TextReader reader)
    {
        (Reply?, bool) result = (null, true);
        while (await reader.ReadLineAsync() is string line)
        {
            JsonDocument doc;
            try { doc = JsonDocument.Parse(line); }
            catch (JsonException) { continue; } // WSL or a login profile may print a banner.
            using (doc)
            {
                var e = doc.RootElement;
                if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty("type", out var type)
                    || type.GetString() != "result") continue;
                var id = e.TryGetProperty("session", out var s) ? Path.GetFileName(s.GetString()) : null;
                result = (new Reply(e.GetProperty("summary").GetString() ?? "", id),
                    e.GetProperty("status").GetString() == "error");
            }
        }
        return result;
    }
}
