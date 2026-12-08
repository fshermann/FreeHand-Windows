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

public sealed class NativeHarness : IHarness
{
    public static ProcessStartInfo Command(string folder, string? sessionId)
    {
        // Resolve the native launcher independently of the untrusted project working directory.
        string exe = Environment.GetEnvironmentVariable("FREEHAND_WINDOWS_CLI") ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin", "freehand.exe");
        if (!Path.IsPathFullyQualified(exe)) throw new IOException("FREEHAND_WINDOWS_CLI must be an absolute path.");
        var start = new ProcessStartInfo(exe)
        {
            WorkingDirectory = folder, UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8
        };
        foreach (var arg in new[] { "--json", "-p", "-" }) start.ArgumentList.Add(arg);
        if (sessionId != null) { start.ArgumentList.Add("--resume"); start.ArgumentList.Add(sessionId); }
        return start;
    }

    public async Task<Reply> SendAsync(string folder, string? sessionId, string prompt)
    {
        using var process = Process.Start(Command(folder, sessionId)) ?? throw new IOException("Could not start the Windows CLI.");
        // Activity on stderr can be large and may contain private tool output. Drain it, don't store it.
        var errors = process.StandardError.BaseStream.CopyToAsync(Stream.Null);
        var result = ReadResult(process.StandardOutput);
        try { await process.StandardInput.WriteAsync(prompt); }
        finally { process.StandardInput.Close(); }
        await Task.WhenAll(process.WaitForExitAsync(), errors);
        var (reply, failed) = await result;
        if (reply == null) throw new IOException("No reply from Freehand. Run freehand --version and freehand login in PowerShell.");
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
            catch (JsonException) { continue; }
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
