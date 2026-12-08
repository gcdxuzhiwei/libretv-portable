using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

[assembly: AssemblyTitle("LibreTV 启动器")]
[assembly: AssemblyProduct("LibreTV Launcher")]
[assembly: AssemblyVersion("1.0.1.0")]
[assembly: AssemblyFileVersion("1.0.1.0")]

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        bool firstInstance;
        using (var instance = new Mutex(true, StandaloneDeployment.InstanceName, out firstInstance))
        {
            if (!firstInstance)
            {
                if (new LocalEndpoint().IsReady()) OpenBrowser();
                return;
            }

            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (var launcher = new TrayLauncher()) Application.Run(launcher);
            }
            catch (Exception error)
            {
                MessageBox.Show(error.Message, "LibreTV 启动器", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                instance.ReleaseMutex();
            }
        }
    }

    internal static void OpenBrowser()
    {
        try
        {
            using (Process.Start(new ProcessStartInfo(LocalEndpoint.HomeUrl) { UseShellExecute = true })) { }
        }
        catch (Exception error)
        {
            MessageBox.Show("无法打开默认浏览器。可以手动访问 " + LocalEndpoint.HomeUrl +
                "。\n\n" + error.Message, "LibreTV", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}

internal sealed class TrayLauncher : ApplicationContext
{
    private readonly StandaloneDeployment deployment = new StandaloneDeployment();
    private readonly NotifyIcon tray;
    private readonly ContextMenuStrip menu = new ContextMenuStrip();
    private readonly ToolStripMenuItem statusItem = new ToolStripMenuItem { Enabled = false };
    private readonly ToolStripMenuItem openItem = new ToolStripMenuItem("打开 LibreTV");
    private readonly ToolStripMenuItem startItem = new ToolStripMenuItem("启动项目");
    private readonly ToolStripMenuItem stopItem = new ToolStripMenuItem("停止项目并退出");
    private readonly Timer startupTimer = new Timer { Interval = 50 };
    private readonly Timer healthTimer = new Timer { Interval = 8000 };
    private readonly Icon runningIcon = LoadIcon("LibreTV-running.ico");
    private readonly Icon idleIcon = LoadIcon("LibreTV-idle.ico");
    private bool busy;
    private bool ready;
    private int consecutiveMisses;

    internal TrayLauncher()
    {
        menu.Items.AddRange(new ToolStripItem[] { statusItem, openItem, startItem, new ToolStripSeparator(), stopItem });
        tray = new NotifyIcon { ContextMenuStrip = menu, Icon = idleIcon, Visible = true };
        openItem.Click += delegate { Program.OpenBrowser(); };
        tray.MouseDoubleClick += delegate(object sender, MouseEventArgs args)
        {
            if (args.Button == MouseButtons.Left && ready && !busy) Program.OpenBrowser();
        };
        startItem.Click += async delegate { await StartProject(); };
        stopItem.Click += async delegate { await StopProject(); };
        startupTimer.Tick += async delegate
        {
            startupTimer.Stop();
            await StartProject();
        };
        healthTimer.Tick += async delegate { await UpdateHealth(); };
        UpdateTray("准备启动", false, true);
        startupTimer.Start();
    }

    private static Icon LoadIcon(string resource)
    {
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
        using (var icon = new Icon(stream)) return (Icon)icon.Clone();
    }

    private void UpdateTray(string state, bool isReady, bool isBusy)
    {
        busy = isBusy;
        ready = isReady;
        statusItem.Text = state;
        tray.Text = "LibreTV · " + state;
        tray.Icon = isReady ? runningIcon : idleIcon;
        openItem.Enabled = isReady && !isBusy;
        startItem.Visible = !isReady && !isBusy;
        stopItem.Enabled = !isBusy;
    }

    private async Task StartProject()
    {
        healthTimer.Stop();
        UpdateTray("正在启动", false, true);
        try
        {
            await Task.Run(() => deployment.Start());
        }
        catch (Exception error)
        {
            UpdateTray("启动失败", false, false);
            MessageBox.Show(error.Message, "LibreTV 启动失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        consecutiveMisses = 0;
        UpdateTray("运行中", true, false);
        healthTimer.Start();
        Program.OpenBrowser();
    }

    private async Task StopProject()
    {
        healthTimer.Stop();
        UpdateTray("正在停止", false, true);
        try
        {
            await Task.Run(() => deployment.Stop());
        }
        catch (Exception error)
        {
            UpdateTray("停止失败", false, false);
            healthTimer.Start();
            MessageBox.Show(error.Message, "LibreTV 停止失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        ExitThread();
    }

    private async Task UpdateHealth()
    {
        if (busy) return;
        healthTimer.Stop();
        var isReady = await Task.Run(() => deployment.IsReady());
        if (busy) return;
        consecutiveMisses = isReady ? 0 : consecutiveMisses + 1;
        if (isReady || consecutiveMisses >= 2) UpdateTray(isReady ? "运行中" : "服务未响应", isReady, false);
        healthTimer.Start();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            startupTimer.Dispose();
            healthTimer.Dispose();
            tray.Visible = false;
            tray.Dispose();
            menu.Dispose();
            runningIcon.Dispose();
            idleIcon.Dispose();
            deployment.Dispose();
        }
        base.Dispose(disposing);
    }
}
