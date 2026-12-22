# Agent Desk

A small Windows desktop companion widget for Codex, Claude, and Grok. It sits just above the taskbar, stays on top, and can be dragged to a preferred corner. Double-click the tray icon to show or hide it; right-click the widget to cycle each companion through automatic process detection, forced working, and forced ready.

## Run

Build with the .NET 8 SDK on Windows:

```powershell
dotnet run
```

The widget checks for processes with names containing `codex`, `claude`, or `grok` every three seconds. Process detection works best for the command-line agents; if a provider uses another process name, use that companion's right-click menu to set its state. The tray icon can be used to bring the widget back after hiding it.

## Build the installer package

Run `./build-installer.ps1` in PowerShell. This publishes a self-contained Windows x64 build and creates `dist/AgentDesk-Installer.zip`. Extract the ZIP and run `Install-AgentDesk.cmd`. The installer copies Agent Desk to `%LOCALAPPDATA%\Programs\AgentDesk` and adds Start menu and desktop shortcuts. It does not require administrator rights. To remove it, use the included uninstall shortcut or `Uninstall-AgentDesk.cmd` from the extracted package.
