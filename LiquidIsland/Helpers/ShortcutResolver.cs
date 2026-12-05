using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace LiquidIsland.Helpers;

/// <summary>
/// Resolves Windows .lnk shortcut files safely via COM IShellLinkW without executing anything.
/// Extracts target path, arguments, working directory, AND custom icon location/index.
/// Also flags script hosts (cmd, powershell, wscript, mshta, etc.) so the launcher warns users.
/// </summary>
public static class ShortcutResolver
{
    private static readonly HashSet<string> ScriptHostExes = new(StringComparer.OrdinalIgnoreCase)
    {
        "cmd.exe", "powershell.exe", "pwsh.exe", "wscript.exe", "cscript.exe", "mshta.exe", "rundll32.exe"
    };

    [ComImport]
    [Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink { }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, IntPtr pfd, uint fFlags);
        void GetIDList(out IntPtr ppidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
        void GetHotkey(out short pwHotkey);
        void SetHotkey(short wHotkey);
        void GetShowCmd(out int piShowCmd);
        void SetShowCmd(int iShowCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
        void Resolve(IntPtr hwnd, uint fFlags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }

    public sealed record ResolvedShortcut(
        string TargetPath,
        string Arguments,
        string WorkingDirectory,
        bool IsScriptHost,
        string IconLocationPath = "",
        int IconIndex = 0);

    public static bool IsScriptHostExecutable(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        return ScriptHostExes.Contains(Path.GetFileName(path));
    }

    public static ResolvedShortcut? Resolve(string lnkPath)
    {
        if (string.IsNullOrWhiteSpace(lnkPath) || !File.Exists(lnkPath))
            return null;

        object? shellObj = null;
        try
        {
            shellObj = new ShellLink();
            var link = (IShellLinkW)shellObj;
            var file = (IPersistFile)shellObj;
            file.Load(lnkPath, 0); // STGM_READ

            var targetBuf = new StringBuilder(1024);
            var argsBuf = new StringBuilder(2048);
            var dirBuf = new StringBuilder(1024);
            var iconBuf = new StringBuilder(1024);

            link.GetPath(targetBuf, targetBuf.Capacity, IntPtr.Zero, 0);
            link.GetArguments(argsBuf, argsBuf.Capacity);
            link.GetWorkingDirectory(dirBuf, dirBuf.Capacity);
            link.GetIconLocation(iconBuf, iconBuf.Capacity, out int iconIndex);

            string target = Environment.ExpandEnvironmentVariables(targetBuf.ToString().Trim());
            string args = argsBuf.ToString().Trim();
            string workDir = Environment.ExpandEnvironmentVariables(dirBuf.ToString().Trim());
            string iconPath = Environment.ExpandEnvironmentVariables(iconBuf.ToString().Trim());

            if (string.IsNullOrWhiteSpace(target))
                return null;

            return new ResolvedShortcut(
                TargetPath: target,
                Arguments: args,
                WorkingDirectory: workDir,
                IsScriptHost: IsScriptHostExecutable(target),
                IconLocationPath: iconPath,
                IconIndex: iconIndex);
        }
        catch
        {
            return null;
        }
        finally
        {
            if (shellObj is not null)
                Marshal.FinalReleaseComObject(shellObj);
        }
    }
}
