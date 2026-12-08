using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

internal sealed class StandaloneDeployment : IDisposable
{
    internal const string InstanceName = @"Local\LibreTVPortable.8080";
    private readonly string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LibreTVPortable");
    private readonly LocalEndpoint endpoint = new LocalEndpoint();
    private readonly ConcurrentQueue<string> messages = new ConcurrentQueue<string>();
    private Process child;

    internal void Start()
    {
        if (child != null && !child.HasExited && IsReady()) return;
        Stop();
        RequirePort();
        var runtime = EnsureRuntime();
        var settings = new ProcessStartInfo(Path.Combine(runtime, "node.exe"), "libretv-portable-entry.mjs")
        {
            WorkingDirectory = runtime,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        settings.EnvironmentVariables["PASSWORD"] = ReadPassword();
        settings.EnvironmentVariables.Remove("NODE_OPTIONS");
        settings.EnvironmentVariables.Remove("NODE_PATH");
        string oldMessage;
        while (messages.TryDequeue(out oldMessage)) { }

        child = Process.Start(settings);
        child.OutputDataReceived += SaveLine;
        child.ErrorDataReceived += SaveLine;
        child.BeginOutputReadLine();
        child.BeginErrorReadLine();

        try
        {
            var wait = Stopwatch.StartNew();
            do
            {
                if (child.HasExited)
                {
                    child.WaitForExit();
                    throw StartupError("LibreTV 未能启动。");
                }
                if (IsReady()) return;
                Thread.Sleep(250);
            }
            while (wait.Elapsed.TotalSeconds < 45);
            throw StartupError("LibreTV 在 45 秒内没有就绪。");
        }
        catch
        {
            Stop();
            throw;
        }
    }

    internal bool IsReady()
    {
        return endpoint.IsReady();
    }

    internal void Stop()
    {
        if (child == null) return;
        if (!child.HasExited)
        {
            try { child.StandardInput.Close(); }
            catch (IOException) { }
            if (!child.WaitForExit(4500))
            {
                try { child.Kill(); }
                catch (InvalidOperationException) { }
                if (!child.WaitForExit(3000)) throw new InvalidOperationException("LibreTV 没有结束，请重试停止。");
            }
        }
        child.Dispose();
        child = null;
    }

    public void Dispose()
    {
        Stop();
    }

    private static void RequirePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, LocalEndpoint.Port);
        try
        {
            listener.ExclusiveAddressUse = true;
            listener.Start();
        }
        catch (SocketException error)
        {
            throw new InvalidOperationException("8080 端口不可用。请先停止正在使用该端口的程序，再启动 LibreTV。", error);
        }
        finally { listener.Stop(); }
    }

    private string EnsureRuntime()
    {
        string bundleId;
        using (var reader = new StreamReader(OpenEmbedded("portable.id"), Encoding.ASCII)) bundleId = reader.ReadToEnd().Trim();
        if (bundleId.Length != 64 || !System.Text.RegularExpressions.Regex.IsMatch(bundleId, "^[0-9a-f]+$"))
            throw new InvalidOperationException("内置运行包标识有误。");

        Directory.CreateDirectory(data);
        var runtime = Path.Combine(data, "v-" + bundleId.Substring(0, 16));
        if (RuntimePresent(runtime)) return runtime;
        var staging = Path.Combine(data, "extract-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try
        {
            using (var payload = OpenEmbedded("portable.zip"))
            using (var archive = new ZipArchive(payload, ZipArchiveMode.Read))
                ZipFileExtensions.ExtractToDirectory(archive, staging);
            if (!RuntimePresent(staging)) throw new InvalidOperationException("内置运行包缺少运行文件。");
            if (Directory.Exists(runtime)) Directory.Move(runtime, staging + "-previous");
            Directory.Move(staging, runtime);
            return runtime;
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
        }
    }

    private static bool RuntimePresent(string directory)
    {
        return File.Exists(Path.Combine(directory, "node.exe")) && File.Exists(Path.Combine(directory, "libretv-portable-entry.mjs"))
            && File.Exists(Path.Combine(directory, "local-login.mjs")) && File.Exists(Path.Combine(directory, "sources.json"))
            && File.Exists(Path.Combine(directory, "app", "server.js")) && File.Exists(Path.Combine(directory, "app", ".next", "BUILD_ID"));
    }

    private static Stream OpenEmbedded(string name)
    {
        var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        if (stream == null) throw new InvalidOperationException("可执行文件缺少内置运行包。");
        return stream;
    }

    private string ReadPassword()
    {
        var path = Path.Combine(data, "session-secret.txt");
        if (File.Exists(path)) return File.ReadAllText(path, Encoding.ASCII).Trim();
        var bytes = new byte[32];
        using (var random = RandomNumberGenerator.Create()) random.GetBytes(bytes);
        var password = BitConverter.ToString(bytes).Replace("-", "");
        using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
        using (var writer = new StreamWriter(file, Encoding.ASCII)) writer.WriteLine(password);
        return password;
    }

    private void SaveLine(object sender, DataReceivedEventArgs args)
    {
        if (string.IsNullOrWhiteSpace(args.Data)) return;
        messages.Enqueue(args.Data);
        string oldMessage;
        if (messages.Count > 10) messages.TryDequeue(out oldMessage);
    }

    private Exception StartupError(string title)
    {
        var output = string.Join("\n", messages.ToArray());
        if (output.Length > 1500) output = output.Substring(output.Length - 1500);
        return new InvalidOperationException(title + "\n\n" + output);
    }
}
