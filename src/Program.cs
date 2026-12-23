using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Security.Principal;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;

namespace KokiRP
{
    class LauncherForm : Form
    {
        const string ManifestUrl = "https://github.com/vasokh2008-glitch/KokiRP-Launcher/releases/download/live/manifest.json";
        const string SampKey = @"HKEY_CURRENT_USER\Software\SAMP", OwnKey = @"HKEY_CURRENT_USER\Software\KokiRP";

        static readonly Color Petrol = Color.FromArgb(0x12, 0x3C, 0x4A), Deep = Color.FromArgb(0x0C, 0x2B, 0x36),
            Plate = Color.FromArgb(0xF6, 0xF4, 0xEC), Ink = Color.FromArgb(0x17, 0x20, 0x26),
            Lamp = Color.FromArgb(0xFF, 0xC5, 0x2E), Mist = Color.FromArgb(0xB9, 0xD0, 0xD6);

        readonly Installer installer;
        readonly TextBox name = new TextBox(), address = new TextBox();
        readonly Label folderLabel = new Label(), status = new Label();
        readonly Button change = new Button(), play = new Button();
        readonly CheckBox test = new CheckBox();
        readonly Panel bar = new Panel(), fill = new Panel();
        readonly string manifestUrl;
        string folder;
        Manifest manifest;

        LauncherForm(string manifestUrl)
        {
            this.manifestUrl = manifestUrl;
            installer = new Installer((text, percent) => { if (InvokeRequired) BeginInvoke((Action)(() => Report(text, percent))); else Report(text, percent); });
            folder = Registry.GetValue(OwnKey, "GameFolder", null) as string;

            SuspendLayout();
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = "KokiRP";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            ClientSize = new Size(720, 480);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Petrol;
            ForeColor = Plate;
            Font = new Font("Bahnschrift", 11);

            Add(new Label { Text = "KokiRP", Font = new Font("Bahnschrift", 40, FontStyle.Bold), AutoSize = true }, 32, 20);

            test.Text = "Test version (may crash)";
            test.AutoSize = true;
            test.Visible = false;
            test.Checked = Registry.GetValue(OwnKey, "Test", 0) as int? == 1;
            Add(test, 480, 44);

            // The name field is a licence plate.
            Add(new Label { Text = "Your character's name, like Koki_Beridze", ForeColor = Mist, AutoSize = true }, 40, 112);
            var plate = new Panel { BackColor = Plate, Size = new Size(640, 92) };
            var band = new Panel { BackColor = Color.FromArgb(0x1F, 0x4F, 0xA8), Size = new Size(44, 92) };
            band.Controls.Add(new Label { Text = "RP", ForeColor = Plate, Font = new Font("Bahnschrift", 14, FontStyle.Bold), TextAlign = ContentAlignment.BottomCenter, Dock = DockStyle.Fill, Padding = new Padding(0, 0, 0, 8) });
            name.BorderStyle = BorderStyle.None;
            name.BackColor = Plate;
            name.ForeColor = Ink;
            name.Font = new Font("Bahnschrift", 34, FontStyle.Bold);
            name.TextAlign = HorizontalAlignment.Center;
            name.MaxLength = 20;
            name.AccessibleName = "Character name";
            name.Text = Registry.GetValue(SampKey, "PlayerName", "") as string;
            name.SetBounds(56, 18, 572, 56);
            plate.Controls.Add(band);
            plate.Controls.Add(name);
            Add(plate, 40, 140);

            Add(new Label { Text = "Server address", ForeColor = Mist, AutoSize = true }, 40, 258);
            address.BorderStyle = BorderStyle.FixedSingle;
            address.BackColor = Deep;
            address.ForeColor = Plate;
            address.AccessibleName = "Server address";
            address.Text = Registry.GetValue(OwnKey, "Server", "") as string;
            address.Size = new Size(500, 28);
            address.TextChanged += (s, e) => ShowAction();
            Add(address, 180, 254);

            folderLabel.AutoEllipsis = true;
            folderLabel.Size = new Size(500, 24);
            folderLabel.TextAlign = ContentAlignment.MiddleLeft;
            Add(folderLabel, 40, 304);
            Style(change, "Change folder", Petrol, Plate);
            change.FlatAppearance.BorderColor = Mist;
            change.Size = new Size(130, 34);
            change.Click += (s, e) => ChooseFolder();
            Add(change, 550, 299);

            status.ForeColor = Mist;
            status.Size = new Size(430, 60);
            status.TextAlign = ContentAlignment.BottomLeft;
            Add(status, 40, 362);
            bar.BackColor = Deep;
            bar.Size = new Size(430, 8);
            fill.BackColor = Lamp;
            fill.Size = new Size(0, 8);
            bar.Controls.Add(fill);
            Add(bar, 40, 432);

            Style(play, "Play", Lamp, Ink);
            play.FlatAppearance.BorderSize = 0;
            play.Font = new Font("Bahnschrift", 20, FontStyle.Bold);
            play.Size = new Size(190, 72);
            play.Click += (s, e) => Run();
            Add(play, 490, 372);
            AcceptButton = play;
            ActiveControl = play;
            ResumeLayout(true);

            ShowFolder();
            ShowAction();
            Load += (s, e) => CheckForUpdates();
        }

        void Add(Control c, int x, int y) { c.Location = new Point(x, y); Controls.Add(c); }

        static void Style(Button b, string text, Color back, Color fore)
        {
            b.Text = text; b.BackColor = back; b.ForeColor = fore; b.FlatStyle = FlatStyle.Flat; b.Cursor = Cursors.Hand;
        }

        void Report(string text, int percent)
        {
            status.Text = text;
            fill.Width = bar.Width * percent / 100;
        }

        void ShowFolder() { folderLabel.Text = folder ?? "Pick the folder that has your GTA San Andreas"; }

        void ShowAction() { play.Text = address.Text.Trim() == "" ? "Install" : "Play"; }

        bool ChooseFolder()
        {
            using (var d = new FolderBrowserDialog { Description = "Pick your GTA San Andreas folder. It has gta_sa.exe inside.", SelectedPath = folder ?? "", ShowNewFolderButton = false })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return false;
                if (!File.Exists(Path.Combine(d.SelectedPath, "gta_sa.exe"))) { Report("That folder has no gta_sa.exe. Pick the one GTA San Andreas is installed in.", 0); return false; }
                if (!Installer.IsGame10US(d.SelectedPath)) { Report("That GTA San Andreas isn't version 1.0 US, so SA-MP can't use it. Pick a 1.0 US copy.", 0); return false; }
                folder = d.SelectedPath;
            }
            Registry.SetValue(OwnKey, "GameFolder", folder);
            ShowFolder();
            Report("", 0);
            return true;
        }

        async void CheckForUpdates()
        {
            await Guard(async () =>
            {
                try { File.Delete(Application.ExecutablePath + ".old"); } catch (Exception) { } // still closing, gone next time
                if (await Refresh()) return;
                if (address.Text.Trim() == "") address.Text = manifest.server;
                Report("Ready", 0);
            });
        }

        // Gets the latest file list. Returns true when a newer launcher has taken over and this one is closing.
        async System.Threading.Tasks.Task<bool> Refresh()
        {
            Report("Checking for updates", 0);
            manifest = await installer.GetManifest(manifestUrl);
            test.Visible = manifest.testFiles.Count > 0;
            if (!await installer.UpdateLauncher(Application.ExecutablePath, manifest.launcher)) return false;
            Process.Start(Application.ExecutablePath);
            Close();
            return true;
        }

        // A crash can leave GTA running with no window. Returns true when no game is left running.
        bool CloseGame()
        {
            if (Process.GetProcessesByName("gta_sa").Length == 0) return true;
            if (MessageBox.Show(this, "GTA San Andreas is still running. After a crash it can stay open without a window.\n\nClose it now? If you're playing in another window, choose No.",
                "KokiRP", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                Report("GTA San Andreas is still running. Close it and try again.", 0);
                return false;
            }
            foreach (var p in Process.GetProcessesByName("gta_sa"))
                using (p)
                {
                    try { p.Kill(); }
                    catch (InvalidOperationException) { } // closed by itself meanwhile
                    catch (Win32Exception) // the game runs as administrator, so closing it needs that too
                    {
                        using (var k = Process.Start(new ProcessStartInfo("taskkill", "/F /PID " + p.Id) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden })) k.WaitForExit(10000);
                    }
                }
            for (var i = 0; i < 20 && Process.GetProcessesByName("gta_sa").Length > 0; i++) System.Threading.Thread.Sleep(250);
            if (Process.GetProcessesByName("gta_sa").Length > 0) throw new PlayerException("Windows couldn't close GTA San Andreas. Restart your PC and try again.");
            return true;
        }

        async void Run()
        {
            await Guard(async () =>
            {
                if (!Regex.IsMatch(name.Text, @"^[A-Za-z]+_[A-Za-z]+$") || name.Text.Length < 3)
                    throw new PlayerException("Write your name as Firstname_Lastname, letters only.");
                var server = address.Text.Trim() == "" ? null : Installer.ServerAddress(address.Text);
                if ((folder == null || !Installer.IsGame10US(folder)) && !ChooseFolder()) return;
                if (!CloseGame()) return;

                Registry.SetValue(SampKey, "PlayerName", name.Text);
                Registry.SetValue(OwnKey, "Server", server ?? "");
                Registry.SetValue(OwnKey, "Test", test.Checked ? 1 : 0);
                // Also here, because the launcher may have been open since before an update.
                if (await Refresh()) return;
                if (Installer.HasOtherSamp(folder, manifest) && MessageBox.Show(this,
                    "This folder already has a different SA-MP version. KokiRP will replace it, and servers that need the old version will stop working from this folder.\n\nTo keep both, choose No and give KokiRP its own copy of the game folder.\n\nReplace it?",
                    "KokiRP", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                {
                    Report("Nothing was changed.", 0);
                    return;
                }
                await installer.InstallSamp(folder, manifest.samp);
                await installer.SyncPack(folder, manifest.FilesFor(test.Checked));

                Registry.SetValue(SampKey, "gta_sa_exe", Path.Combine(folder, "gta_sa.exe"));
                if (server == null) { Report("Everything is installed. To play, paste the server address you were given.", 100); return; }
                Process.Start(new ProcessStartInfo(Path.Combine(folder, "samp.exe"), server) { UseShellExecute = true, WorkingDirectory = folder });
                Report("Starting the game", 100);
            });
        }

        async System.Threading.Tasks.Task Guard(Func<System.Threading.Tasks.Task> work)
        {
            play.Enabled = test.Enabled = change.Enabled = name.Enabled = address.Enabled = false;
            try { await work(); }
            catch (PlayerException e) { Report(e.Message, 0); }
            catch (UnauthorizedAccessException e)
            {
                if (new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator)) Report(e.Message, 0);
                else RestartAsAdmin();
            }
            catch (WebException) { Report("The download stopped. Check your internet connection and try again.", 0); }
            catch (Win32Exception e) when (e.NativeErrorCode == 1223) { Report("Windows needs your permission for this. Try again and choose Yes.", 0); }
            catch (Exception e) { Report(e.Message, 0); }
            finally { if (!IsDisposed) play.Enabled = test.Enabled = change.Enabled = name.Enabled = address.Enabled = true; }
        }

        void RestartAsAdmin()
        {
            if (MessageBox.Show(this, "Windows protects this folder. Restart the launcher as administrator?", "KokiRP", MessageBoxButtons.YesNo) != DialogResult.Yes) { Report("The folder is protected, so nothing could be installed.", 0); return; }
            try { Process.Start(new ProcessStartInfo(Application.ExecutablePath) { UseShellExecute = true, Verb = "runas" }); Close(); }
            catch (Win32Exception) { Report("The folder is protected, so nothing could be installed.", 0); }
        }

        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new LauncherForm(args.Length > 0 ? args[0] : ManifestUrl)); // the argument is for testing
        }
    }
}
