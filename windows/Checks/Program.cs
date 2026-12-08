using Freehand.Windows.Core;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

static void Check(bool value, string name)
{
    if (!value) throw new Exception(name);
    Console.WriteLine("PASS: " + name);
}

string root = Path.Combine(Path.GetTempPath(), "Freehand checks " + Guid.NewGuid());
try
{
    var store = new ConversationStore(root);
    var chat = new Conversation();
    Check(store.Load().Length == 0, "fresh history");
    Check(store.Workspace(chat) != store.Workspace(new Conversation()), "isolated workspaces");
    chat.Messages.Add(new Message("You", "Hello ☀\nsecond line"));
    store.Save(chat);
    chat.SessionId = "session-1";
    chat.Messages.Add(new Message("Freehand", "Reply"));
    store.Save(chat);
    var saved = store.Load().Single();
    Check(saved.SessionId == chat.SessionId && saved.Title == "Hello ☀" && saved.Messages.SequenceEqual(chat.Messages),
        "history and resume ID survive restart");
    chat.Folder = root;
    Check(store.Workspace(chat) == root, "explicit project folder");

    var command = WslHarness.Command(root, "session-1");
    Check(command.ArgumentList.TakeLast(4).SequenceEqual(new[] { "-p", "-", "--resume", "session-1" }), "resume args");
    var (reply, failed) = await WslHarness.ReadResult(new StringReader("""
        login banner
        {"type":"text","text":"partial"}
        {"type":"result","status":"done","summary":"Hello ☀","session":"/tmp/sessions/s1"}
        """));
    Check(!failed && reply == new Reply("Hello ☀", "s1"), "final reply and session extraction");
    (_, failed) = await WslHarness.ReadResult(new StringReader("{\"type\":\"result\",\"status\":\"error\",\"summary\":\"setup\"}"));
    Check(failed, "CLI setup error");
    Check((await WslHarness.ReadResult(new StringReader(""))).Item1 == null, "missing CLI response");

    if (args.Contains("--wsl"))
    {
        // Same launcher, cwd, and argument forwarding as a turn, but never contacts a model.
        var probe = WslHarness.Command(Environment.CurrentDirectory, null);
        for (int i = 0; i < 3; i++) probe.ArgumentList.RemoveAt(probe.ArgumentList.Count - 1);
        probe.ArgumentList.Add("--version");
        using var p = Process.Start(probe)!;
        p.StandardInput.Close();
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        await Task.WhenAll(stdout, stderr, p.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20)));
        Check(p.ExitCode == 0 && stdout.Result.Contains("freehand "), "live WSL CLI version probe");
    }
}
finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
