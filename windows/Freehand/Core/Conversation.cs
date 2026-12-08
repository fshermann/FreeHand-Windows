using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Freehand.Windows.Core;

public sealed record Message(string Speaker, string Text);

public sealed class Conversation
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string? Folder { get; set; }
    public bool NativeSession { get; set; }
    public string? SessionId { get; set; }
    public ObservableCollection<Message> Messages { get; init; } = [];
    public string Title => Messages.FirstOrDefault()?.Text.Split('\n')[0] ?? "New conversation";
}

public sealed class ConversationStore(string root)
{
    public string Workspace(Conversation chat) => chat.Folder ?? Path.Combine(root, "Workspaces", chat.Id.ToString());

    public Conversation[] Load() => !Directory.Exists(root) ? [] : Directory.GetFiles(root, "*.json")
        .OrderByDescending(File.GetLastWriteTimeUtc)
        .Select(path => JsonSerializer.Deserialize<Conversation>(File.ReadAllText(path))
            ?? throw new InvalidDataException("Empty conversation file: " + Path.GetFileName(path))).ToArray();

    public void Save(Conversation chat)
    {
        Directory.CreateDirectory(root);
        string file = Path.Combine(root, chat.Id + ".json"), temp = file + "." + Guid.NewGuid() + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(chat));
            File.Move(temp, file, true);
        }
        finally { File.Delete(temp); }
    }
}
