# Agent Desk

A small Windows desktop widget: an isometric pixel-art office where Codex, Claude, and Grok work as little minis. It stays on top, starts in the bottom right corner, and turns to suit whichever corner it is dragged to.

- **Click a mini** to bring that agent's window forward. **Drag** the office to move it; the position is remembered.
- **Right-click** to cycle an agent through auto, forced working, and forced ready, to snap to a corner, or to hide.
- **Tray icon:** click to show or hide the office. It flashes and plays a sound when an agent starts waiting for you.
- Starting the same executable again replaces the running copy.

## Run

Build with the .NET 8 SDK on Windows:

```powershell
dotnet run
```

### How agent states are found

An agent is in the office while a process with `codex`, `claude`, or `grok` in its name is running. For Codex and Claude Code, the end of each recent session log (`~/.codex/sessions`, `~/.claude/projects`) then shows whether it is working, waiting, or finished. The logs are only read. Bubbles use fixed activity text and the project folder name, never prompt or reply text.

Limits:

- Grok has no supported session log, so it shows as idle while it runs. Use the right-click menu to change it.
- Logs do not record permission prompts directly. A file edit pending for over 10 seconds counts as waiting, as does a Codex command that asked for extra permissions. A Claude command awaiting permission looks like a running one.

### Check without Windows

```bash
dotnet run --project tools/OfficeCheck
```

```bash
dotnet run --project tools/ArtPreview -- Assets/comaapps-logo.png preview
```

Installed copies check the public GitHub Releases feed every six hours and automatically stage and apply a newer Windows x64 release. Development copies do not self-update. Pushing a version tag such as `v1.0.1` builds the self-contained executable and publishes it as a release asset through the included GitHub Actions workflow.

## Build the installer package

GitHub Actions also builds a conventional per-user `AgentDesk-Setup.exe` with Inno Setup when a version tag is pushed. The setup installs under `%LOCALAPPDATA%\Programs\AgentDesk`, creates a Start menu shortcut, offers an optional desktop shortcut, and can launch Agent Desk when setup finishes.

Run `./build-installer.ps1` in PowerShell. This publishes a self-contained Windows x64 build and creates `dist/AgentDesk-Installer.zip`. Extract the ZIP and run `Install-AgentDesk.cmd`. The installer copies Agent Desk to `%LOCALAPPDATA%\Programs\AgentDesk` and adds Start menu and desktop shortcuts. It does not require administrator rights. To remove it, use the included uninstall shortcut or `Uninstall-AgentDesk.cmd` from the extracted package.
