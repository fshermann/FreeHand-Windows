# Freehand for Windows

A small native WPF client inspired by the Mac beta's light theme. The window, keyboard input, transcript and folder
picker are Windows controls, not a web view. The wordmark and tagline are PNG renderings of the upstream artwork in
`src/freehand/web/`. Microsoft's MIT license is retained at the repository root.

## Run

The UI needs Windows 10/11 and the **.NET 10 Desktop Runtime**. No Python, Node or Electron is required on Windows.
For real replies, install Freehand in the **default WSL2 distro** and configure a provider there. For example, from
this fork's root in WSL, with `uv` installed:

```bash
uv tool install .
~/.local/bin/freehand login
~/.local/bin/freehand --version
```

Build from the repository root in PowerShell with the **.NET 10 SDK**:

```powershell
dotnet publish windows/Freehand -c Release -o windows/dist
.\windows\dist\Freehand.Windows.exe
```

Keep the files in `dist` together. For development, `dotnet run --project windows/Freehand` builds and launches.

## First conversation

Type a message and press **Enter**; **Shift+Enter** adds a line. By default each chat gets its own working folder.
To work on an existing local project, use **Choose folder…** before sending the first message. Freehand runs with
your WSL account's permissions; a workspace is not a sandbox. Select a conversation to resume it or use **Ctrl+N**
to start another. The app shows the final reply, not a live tool timeline.

The sidebar lists chats started in this app. Its readable local transcripts and default workspaces live under
`%LOCALAPPDATA%\Freehand.Windows`. Freehand itself keeps credentials and canonical sessions inside WSL; the client
passes the saved session ID on follow-ups. No WSL or account is required just to open the UI.

## Extend and verify

- `Freehand/MainWindow.xaml` and `App.xaml`: layout and shared button/brush resources.
- `Freehand/MainWindow.xaml.cs`: native user actions. One send runs at a time.
- `Freehand/Core/Harness.cs`: `IHarness` is the boundary for a future Windows backend. The WSL adapter sends text
  via UTF-8 stdin, reads the CLI's JSON result and never stores credentials or raw tool activity.
- `Freehand/Core/Conversation.cs`: transcript model, workspace selection and atomic per-chat JSON saves.

Offline checks (no model calls), from the repository root:

```powershell
dotnet run --project windows/Checks -c Release
.\windows\Checks\smoke.ps1
```

Add `-- --wsl` to the first command to also verify the real CLI launcher using `freehand --version`.
The smoke script opens a window, types a draft through Windows UI Automation, starts a new conversation, and exits.
