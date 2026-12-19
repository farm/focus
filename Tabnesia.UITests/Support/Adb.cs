using System.Diagnostics;

namespace Tabnesia.UITests;

/// <summary>Commands to the one test emulator. Never a phone: the tests erase the app's data.</summary>
static class Adb
{
    public static string Sdk { get; } = Environment.GetEnvironmentVariable("ANDROID_HOME") ?? "";
    public static string Serial { get; set; } = "";

    static string Exe => Path.Combine(Sdk, "platform-tools", OperatingSystem.IsWindows() ? "adb.exe" : "adb");

    public static string Run(params string[] args) => System.Text.Encoding.UTF8.GetString(RunRaw(args));

    /// <summary>A shell command on the emulator. Quote anything the shell would expand.</summary>
    public static string Shell(string command) => Run("shell", command).Trim();

    /// <summary>Starts a command without waiting for it.</summary>
    public static Process Start(params string[] args)
    {
        var start = new ProcessStartInfo(Exe) { RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true };
        foreach (var arg in new[] { "-s", Serial }.Concat(args))
            start.ArgumentList.Add(arg);
        var process = Process.Start(start)!;
        process.StandardInput.Close();
        return process;
    }

    public static byte[] RunRaw(params string[] args)
    {
        using var process = Start(args);
        var error = process.StandardError.ReadToEndAsync();
        using var output = new MemoryStream();
        var copy = process.StandardOutput.BaseStream.CopyToAsync(output);
        if (!process.WaitForExit(TimeSpan.FromSeconds(60)))
        {
            process.Kill();
            throw new TimeoutException($"adb {string.Join(' ', args)} took over a minute");
        }
        copy.Wait();
        if (process.ExitCode != 0 && args[0] != "shell") // shell passes on the command's own exit code
            throw new InvalidOperationException($"adb {string.Join(' ', args)}: {error.Result}");
        return output.ToArray();
    }
}
