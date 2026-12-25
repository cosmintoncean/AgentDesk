# Agent Desk

A small Windows desktop widget: an isometric pixel-art office where Codex, Claude, and Grok work as little minis, joined by Ollama as the writer and ComfyUI as the artist. It stays on top, starts in the bottom right corner, and is mirrored on the left half of the screen.

- **Click a mini** to bring that agent's window forward. **Drag** the office to move it; the position is remembered.
- **Right-click** to cycle an agent through auto, forced working, and forced ready, to snap to a corner, or to hide.
- **Tray icon:** click to show or hide the office. It flashes and plays a sound when an agent starts waiting for you.
- **Rest the mouse on a mini** for its project, git branch, time on the task, and last test result.
- **At a usage limit**, a mini stays at its desk with a game, its phone, or a nap. The bubble shows when the limit resets, if the agent says so.
- **Idle minis** use the sofa and the coffee machine, look out of the window, water the plant, dance, juggle, play the guitar, and doze off after ten minutes. Two of them chat, throw a ball, or play rock, paper, scissors. A mini leaves through the door when its app closes.
- **Ollama** types on a typewriter while a model answers, and **ComfyUI** paints at the easel, or films when it makes a video. In their free time one reads, takes notes and recites; the other sketches and takes photos.
- **The office cat** naps, wanders, and sits on desks nobody is using. Prefer a dog? **Right-click > Office dog**. The dog, a black shepherd, stays on the floor, greets whoever comes in, chases its tail, chews its bone, and howls along with the guitar. Idle minis play fetch with it, give it treats, rub its belly, and walk it on the leash. Click either one to stroke it; the dog may show you a trick. Untick it to have none.
- **The whiteboard** counts today's finished tasks and passed and failed test runs. Click it for the full recap.
- The windows follow the time of day, and the office decorates itself in December and late October.
- Only one office runs per signed-in user. Starting Agent Desk again, from any folder, replaces the running copy.

## Install

Download `AgentDesk-Setup.exe` from the [latest release](https://github.com/cosmintoncean/AgentDesk/releases/latest) and run it. It needs no administrator rights. The installed copy looks for a new release when it starts and every six hours, checks the download against GitHub's checksum, and restarts as the new version. **Right-click > Check for updates** does the same at once.

## Live updates and approvals

Without setup, Agent Desk reads session logs, which show most things a second or two late and cannot show permission prompts. Right-click and choose **Live updates from Claude**, **Codex**, or **Grok** to add hooks to that agent. The office then knows at once when a turn starts, ends, or needs you.

| | Claude Code | Codex | Grok |
| --- | --- | --- | --- |
| Hooks are added to | `~/.claude/settings.json` | `~/.codex/hooks.json` | `~/.grok/hooks/agentdesk.json` |
| Afterwards | Start a new session | Restart, then trust the hooks when Codex asks | Restart |
| Approve from the office | Yes. The terminal prompt works at the same time | Yes. The terminal prompt appears after the card is closed, or after 30 seconds | No, only shows that it waits |

When Claude or Codex asks for permission, a card beside the office shows the whole command. **Allow once** and **Deny** answer it; **Answer in terminal** or no answer leaves the decision to the agent's own prompt. Nothing is ever allowed without a click.

Your other settings in those files are kept, and the first change leaves a copy named `.before-agentdesk`. Choose the menu item again to remove the hooks. Uninstalling removes them too. Reports go only to `127.0.0.1:47831` on this PC and must carry a secret kept in `%LOCALAPPDATA%\AgentDesk`. Prompts, replies, and tool output are not stored.

### Claude cloud sessions

Sessions on claude.ai/code run in the cloud, where Agent Desk cannot see them. **Right-click > Claude cloud sessions** gives you a setup script for your cloud environment and an address on [ntfy](https://ntfy.sh) through which new sessions then report. Allow the domain `ntfy.sh` in that environment.

Reports hold an event name, the kind of tool, and when a usage limit resets. They never hold text, code, or project names. Anyone who knows the address can read them. The current tool is only reported every four minutes, to send few messages.

**The free ntfy server is not dependable for this.** It takes 250 messages a day from each internet address, and cloud sessions share theirs with other people. Once those are used up, reports are lost until the next day, and a mini can stay at its desk for up to 30 minutes after its session has stopped. A relay of your own avoids this: an ntfy server, or any address that takes a `POST` and returns the reports after an id as JSON lines from `/json?since=<id>`. The office asks such a relay every 8 seconds while a session is active and every 30 seconds otherwise. Put its address in the window before you copy the script.

## Ollama and ComfyUI

Both are found by themselves when they run on this PC. There is nothing to set up. **Right-click > Ollama in the office** or **ComfyUI in the office** turns either off.

| | Ollama | ComfyUI |
| --- | --- | --- |
| Looks at | `127.0.0.1:11434`, or the port in `OLLAMA_HOST` | `127.0.0.1:8188`, or `8000` while the desktop app is open |
| In the office | While its server runs, which on Windows is usually from sign-in | While its server runs |
| Shows | Loading a model, writing, and the model's name | Painting, editing an image, making or editing a video, making sound |

Ollama's status page does not say when it is writing. The office works that out from the processor time of the model's process and from the moment Ollama plans to unload the model.

For ComfyUI, the kinds of node in the running workflow decide: a node that saves a video means video, and one that loads an image or a video means editing. A workflow made only of unusual custom nodes may be shown as painting. The office reads the names of the node types, never the prompts in them. A ComfyUI started on another port is not found.

## Alerts

- An agent that needs you gets a sound and a flashing tray icon, then up to three reminders, five minutes apart. An agent that is working but silent for 15 minutes is mentioned once.
- **Phone alerts** send a message through [ntfy](https://ntfy.sh) when an agent needs you, or finishes a task longer than five minutes, and the PC has not been touched for three minutes. They are off until you turn them on, and name only the agent.
- Minis react when a test command passes or fails. **Watch GitHub CI** also checks the branch each agent works on once a minute through the [`gh`](https://cli.github.com) command, which must be installed and signed in.

## Run from source

Build with the .NET 8 SDK on Windows:

```powershell
dotnet run
```

### How agent states are found

An agent is in the office while it has an open window, runs in a terminal, or has its page in a browser. An app closed to the tray, an editor extension, or a helper process left behind only counts while it is working. For Codex and Claude Code, the end of each recent session log (`~/.codex/sessions`, `~/.claude/projects`) then shows whether it is working, waiting, or finished. The logs are only read. Bubbles use fixed activity text and the project folder name, never prompt or reply text.

Limits:

- The Grok Build app is the former Cursor and still runs as `Cursor.exe`, so a Cursor from before the change also shows as Grok.
- Without live updates, Grok only shows as idle while it is open. In a browser, that is all any agent shows.
- A browser tab is noticed once it is in front, and remembered for 30 minutes after that.
- Logs do not record permission prompts directly. A file edit pending for over 10 seconds counts as waiting, as does a Codex command that asked for extra permissions. A Claude command awaiting permission looks like a running one.

### Check without Windows

```bash
dotnet run --project tools/OfficeCheck
```

```bash
dotnet run --project tools/ArtPreview -- Assets/comaapps-logo.png preview
```

## Publish a release

Push a tag such as `v1.1.0`. GitHub Actions checks the app, stamps that version into it, builds the installer, and publishes a release with `AgentDesk-Setup.exe` and `AgentDesk.exe`. Installed copies download `AgentDesk.exe`, so that name must stay.

`./build-installer.ps1 -Version 1.1.0` builds a ZIP package locally instead, in `dist/AgentDesk-Installer.zip`. Extract it and run `Install-AgentDesk.cmd`.
