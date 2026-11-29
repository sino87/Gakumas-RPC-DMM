using GakumasRpcLocalization;
using System.Drawing;
using System.Reflection;
using System.Security;
using System.Windows.Forms;
using GakumasRpcStartup;

namespace GakumasDiscordPresence;

internal static class PresenceTray
{
    private const string Title = "Gakumas RPC DMM";

    public static Task RunAsync(PresenceSession session, CancellationToken cancellationToken)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                Run(session, cancellationToken);
                completion.SetResult();
            }
            catch (Exception error) { completion.SetException(error); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return completion.Task;
    }

    private static void Run(PresenceSession session, CancellationToken cancellationToken)
    {
        Application.EnableVisualStyles();
        using var context = new ApplicationContext();
        using var dispatcher = new Control();
        _ = dispatcher.Handle;
        using var menu = new ContextMenuStrip();
        var version = typeof(PresenceTray).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
        menu.Items.Add(new ToolStripLabel($"{Title} v{version}"));
        menu.Items.Add(new ToolStripSeparator());
        var toggle = menu.Items.Add(Text.Get("tray.pause"));
        var startup = new ToolStripMenuItem(Text.Get("tray.startup"));
        menu.Items.Add(startup);
        var startupRegistration = StartupRegistration.CurrentUser;
        var startupLauncher = Path.Combine(AppContext.BaseDirectory, "GakumasRpcStartup.exe");
        var language = new ToolStripMenuItem(Text.Get("ui.language"));
        menu.Items.Add(language);
        var exit = menu.Items.Add(Text.Get("ui.exit"));
        using var appIcon = LoadIcon();
        using var icon = new NotifyIcon
        {
            Icon = appIcon,
            Text = Title,
            ContextMenuStrip = menu,
            Visible = true,
        };

        var paused = false;
        void RefreshLabels()
        {
            toggle.Text = Text.Get(paused ? "tray.resume" : "tray.pause");
            startup.Text = Text.Get("tray.startup");
            language.Text = Text.Get("ui.language");
            exit.Text = Text.Get("ui.exit");
            foreach (ToolStripMenuItem item in language.DropDownItems)
                item.Checked = item.Tag is Locale locale && locale.Code == Text.Current.Code;
        }
        foreach (var locale in LocaleCatalog.Embedded.Locales.OrderBy(locale => locale.Code))
        {
            var item = new ToolStripMenuItem(locale.NativeName) { Tag = locale };
            item.Click += (_, _) =>
            {
                try
                {
                    LanguageSettings.CurrentUser.Save(locale);
                    session.SetLanguage(locale);
                    RefreshLabels();
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
                {
                    MessageBox.Show(Text.Format("ui.settingsError", new { message = error.Message }),
                        Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            };
            language.DropDownItems.Add(item);
        }
        menu.Opening += (_, _) =>
        {
            RefreshLabels();
            try
            {
                startup.Checked = startupRegistration.IsEnabled(startupLauncher);
                startup.Enabled = File.Exists(startupLauncher);
                startup.ToolTipText = startup.Enabled ? "" : Text.Get("ui.repairHint");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
            {
                startup.Checked = false;
                startup.Enabled = false;
                startup.ToolTipText = error.Message;
            }
        };
        startup.Click += (_, _) =>
        {
            try
            {
                startupRegistration.SetEnabled(startupLauncher, !startupRegistration.IsEnabled(startupLauncher));
                startup.Checked = startupRegistration.IsEnabled(startupLauncher);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
            {
                MessageBox.Show(error.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        };
        toggle.Click += (_, _) =>
        {
            session.SetPaused(!paused);
            paused = !paused;
            RefreshLabels();
        };
        exit.Click += (_, _) => context.ExitThread();
        using var registration = cancellationToken.Register(() => dispatcher.BeginInvoke((Action)context.ExitThread));
        Application.Run(context);
    }

    private static Icon LoadIcon()
    {
        using var stream = typeof(PresenceTray).Assembly.GetManifestResourceStream("GakumasDiscordPresence.AppIcon.ico")!;
        return new Icon(stream, SystemInformation.SmallIconSize);
    }
}
