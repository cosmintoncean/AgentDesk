using System.IO;
using System.Runtime.InteropServices;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using AgentDesk.Art;

namespace AgentDesk.Agents;

/// <summary>
/// Adds and removes Agent Desk's entries in each agent's own hook file. Everything else in the file is kept, and the
/// first change leaves a copy beside it.
/// </summary>
public static class HookConfig
{
    private const string Script = "agentdesk-hook";
    private static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Request path that identifies the sender. The secret keeps web pages and other users out.</summary>
    /// <summary>The agents that have hooks.</summary>
    public static readonly AgentKind[] Agents = [AgentKind.Codex, AgentKind.Claude, AgentKind.Grok];

    public static string Address(string token, AgentKind agent) => $"/agentdesk/{token}/{Name(agent)}";

    // Grok loads Claude's hooks as well. With the same command in both files, the reports are at least identical.
    private static string Name(AgentKind agent) => agent == AgentKind.Codex ? "codex" : "claude";

    /// <summary>
    /// The script every hook runs. curl.exe ships with Windows. The short connect limit and fixed exit code mean a closed
    /// widget costs an agent nothing.
    /// </summary>
    public static string ScriptText(string token, int port, bool windows)
    {
        string curl = $"-s --connect-timeout 0.3 -m %LIMIT% --data-binary @- http://127.0.0.1:{port}/agentdesk/{token}/";
        return windows
            ? $"@echo off\r\nset LIMIT=2\r\nif \"%2\"==\"ask\" set LIMIT=50\r\n\"%SystemRoot%\\System32\\curl.exe\" {curl}%1\r\nexit /b 0\r\n"
            : $"#!/bin/sh\nLIMIT=2\n[ \"$2\" = ask ] && LIMIT=50\ncurl {curl.Replace("%LIMIT%", "$LIMIT")}$1\nexit 0\n";
    }

    public static string FilePath(AgentKind agent)
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string Root(string variable, string name) => Environment.GetEnvironmentVariable(variable) ?? Path.Combine(home, name);
        return agent switch
        {
            AgentKind.Claude => Path.Combine(Root("CLAUDE_CONFIG_DIR", ".claude"), "settings.json"),
            AgentKind.Codex => Path.Combine(Root("CODEX_HOME", ".codex"), "hooks.json"),
            _ => Path.Combine(Root("GROK_HOME", ".grok"), "hooks", "agentdesk.json"),
        };
    }

    private static string[] Events(AgentKind agent) => agent switch
    {
        AgentKind.Codex => ["SessionStart", "UserPromptSubmit", "PreToolUse", "PermissionRequest", "PostToolUse", "Stop", "SessionEnd"],
        AgentKind.Claude => ["SessionStart", "UserPromptSubmit", "PreToolUse", "PermissionRequest", "PostToolUse", "PostToolUseFailure", "Notification", "Stop", "StopFailure", "SessionEnd"],
        _ => ["SessionStart", "UserPromptSubmit", "PreToolUse", "PostToolUse", "PostToolUseFailure", "Notification", "Stop", "StopFailure", "StopCancelled", "SessionEnd"],
    };

    private static JsonObject Handler(AgentKind agent, string name, string script, bool windows)
    {
        bool holds = name == "PermissionRequest";
        string[] args = [.. windows ? new[] { "/d", "/c" } : [], script, Name(agent), .. holds ? new[] { "ask" } : []];
        string program = windows ? "cmd.exe" : "/bin/sh";
        var handler = new JsonObject { ["type"] = "command" };
        // Codex takes one line for a shell of its choice, so the line has no quotes and no special characters.
        if (agent == AgentKind.Codex) handler["command"] = program + " " + string.Join(' ', args);
        else
        {
            handler["command"] = program;
            handler["args"] = new JsonArray([.. args.Select(a => (JsonNode)a)]);
            // Tool events happen often, so Claude does not wait for them.
            if (agent == AgentKind.Claude && name is "PreToolUse" or "PostToolUse" or "PostToolUseFailure") handler["async"] = true;
        }
        handler["timeout"] = holds ? 55 : 5;
        return handler;
    }

    /// <summary>Returns the file's new text. Throws <see cref="JsonException"/> rather than touch a file it cannot read.</summary>
    public static string Edit(string? text, AgentKind agent, string? script, bool windows = true)
    {
        var root = string.IsNullOrWhiteSpace(text) ? new JsonObject() : JsonNode.Parse(text) as JsonObject ?? throw new JsonException("The file is not a JSON object.");
        if (root["hooks"] is not (null or JsonObject)) throw new JsonException("\"hooks\" is not an object.");
        var hooks = root["hooks"] as JsonObject ?? new JsonObject();

        foreach (var (name, value) in hooks.ToList())
        {
            if (value is not JsonArray groups) continue;
            foreach (var group in groups.ToList())
            {
                if (group?["hooks"] is not JsonArray handlers) continue;
                int before = handlers.Count;
                foreach (var handler in handlers.ToList())
                    if (handler?.ToJsonString(Pretty).Contains(Script, StringComparison.Ordinal) == true) handlers.Remove(handler);
                if (before > 0 && handlers.Count == 0) groups.Remove(group);
            }
            if (groups.Count == 0) hooks.Remove(name);
        }
        if (script is not null)
            foreach (string name in Events(agent))
            {
                if (hooks[name] is not JsonArray groups) hooks[name] = groups = new JsonArray();
                groups.Add(new JsonObject { ["hooks"] = new JsonArray(Handler(agent, name, script, windows)) });
            }
        if (hooks.Count == 0) root.Remove("hooks");
        else if (root["hooks"] is null) root["hooks"] = hooks;
        return root.ToJsonString(Pretty) + "\n";
    }

    public static bool IsConnected(AgentKind agent)
    {
        try { return File.ReadAllText(FilePath(agent)).Contains(Script, StringComparison.Ordinal); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Writes the hook script and returns its path, in a form that needs no quotes where Windows allows it.</summary>
    public static string WriteScript(string folder, string token, int port, bool windows = true)
    {
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, Script + (windows ? ".cmd" : ".sh")), text = ScriptText(token, port, windows);
        if (!File.Exists(path) || File.ReadAllText(path) != text) File.WriteAllText(path, text);
        return OperatingSystem.IsWindows() && path.Contains(' ') ? ShortPath(path) : path;
    }

    private static string ShortPath(string path)
    {
        var buffer = new char[300];
        uint length = GetShortPathName(path, buffer, (uint)buffer.Length);
        return length > 0 && length < buffer.Length ? new string(buffer, 0, (int)length) : path;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetShortPathNameW")]
    private static extern uint GetShortPathName(string path, char[] buffer, uint size);

    /// <param name="script">Path of the hook script. null disconnects.</param>
    /// <returns>null on success, otherwise a sentence for the user.</returns>
    public static string? Apply(AgentKind agent, string? script)
    {
        string path = FilePath(agent);
        try
        {
            if (agent == AgentKind.Codex && script?.Contains(' ') == true) throw new IOException("the hook script's path contains a space, which Codex cannot run.");
            string? old = File.Exists(path) ? File.ReadAllText(path) : null;
            if (old is null && script is null) return null;
            // Grok has a file of its own for each tool, so there is nothing else in this one.
            if (script is null && agent == AgentKind.Grok) { File.Delete(path); return null; }
            string text = Edit(old, agent, script);
            if (text == old) return null;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string backup = path + ".before-agentdesk";
            if (old is not null && !File.Exists(backup) && agent != AgentKind.Grok) File.Copy(path, backup);
            string temp = path + ".agentdesk-tmp";
            File.WriteAllText(temp, text);
            // The settings may be a link into a dotfiles folder; write through it.
            string target = File.ResolveLinkTarget(path, true)?.FullName ?? path;
            File.Move(temp, target, true);
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return $"{path} was left unchanged: {e.Message}";
        }
    }
}
