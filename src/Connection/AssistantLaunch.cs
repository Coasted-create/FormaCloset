// Modified for Forma Closet from Forma (Apache-2.0).
using System.Diagnostics;

namespace FormaCloset.Connection;

internal enum AssistantAction { Manual, Open, InstallDesktop }
internal enum AssistantOutcome { Prepared, Chat, Terminal, Unavailable, Failed, Desktop }

internal sealed record AssistantLaunch(string Project, AssistantOutcome Outcome, DesktopInstall? Installation = null)
{
    internal static AssistantLaunch Start(AssistantApp app, AssistantAction action, AssistantTools tools,
        string starter, string parent, Action<ProcessStartInfo>? launch = null)
    {
        if (tools.Shell == null || action == AssistantAction.InstallDesktop && app != AssistantApp.ClaudeDesktop)
            throw new InvalidOperationException();
        var project = AssistantWorkspace.Prepare(app, tools.Shell, parent);
        if (action == AssistantAction.Manual) return new(project, AssistantOutcome.Prepared);
        if (action == AssistantAction.InstallDesktop)
            return new(project, AssistantOutcome.Desktop, ClaudeDesktopSetup.Install(ClaudeDesktopSetup.ConfigPath, project, tools.Shell));

        // Windows handles the registered protocol. Only an unsent status request goes into the composer.
        // Never put profile contents, session identifiers or a user's own request into a link.
        launch ??= static start => Process.Start(start)?.Dispose();
        if (app == AssistantApp.Codex && tools.CodexDesktop)
        {
            var url = "codex://new?path=" + Uri.EscapeDataString(project) + "&prompt=" + Uri.EscapeDataString(starter);
            if (TryOpen(new ProcessStartInfo(url) { UseShellExecute = true }, launch))
                return new(project, AssistantOutcome.Chat);
        }

        string? command = app switch
        {
            AssistantApp.Codex => tools.CodexCli,
            AssistantApp.ClaudeCode => tools.ClaudeCli,
            _ => null
        };
        var name = app == AssistantApp.Codex ? "codex" : "claude";
        if (command == null || !Path.IsPathFullyQualified(command) ||
            !string.Equals(Path.GetFileNameWithoutExtension(command), name, StringComparison.OrdinalIgnoreCase) ||
            !new[] { ".exe", ".cmd" }.Contains(Path.GetExtension(command), StringComparer.OrdinalIgnoreCase))
            return new(project, AssistantOutcome.Unavailable);
        // No command string or prompt arguments. The CLI starts interactively in the prepared directory.
        var request = new ProcessStartInfo(command) { UseShellExecute = true, WorkingDirectory = project };
        return new(project, TryOpen(request, launch) ? AssistantOutcome.Terminal : AssistantOutcome.Failed);
    }

    private static bool TryOpen(ProcessStartInfo request, Action<ProcessStartInfo> launch)
    {
        try { launch(request); return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException
            or System.ComponentModel.Win32Exception or NotSupportedException) { return false; }
    }
}
