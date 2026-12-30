using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace TeamToPhone
{
    static class Program
    {
        static TeamsStore store;
        static HttpServer server;
        static string teamsDir;
        static string token;
        static int port;
        static Thread refreshThread;
        static Form form;
        static Label lblStatus;
        static TextBox txtUrl;
        static TextBox txtToken;
        static Label lblInfo;
        static string configPath;

        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            LoadConfig();
            teamsDir = TeamsStore.FindTeamsIndexedDbDir();
            store = new TeamsStore(teamsDir);
            store.Refresh();
            server = new HttpServer(store, token);
            server.Start(port);

            refreshThread = new Thread(RefreshLoop);
            refreshThread.IsBackground = true;
            refreshThread.Start();

            BuildUi();
            Application.Run(form);
        }

        static void LoadConfig()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TeamToPhone");
            try { Directory.CreateDirectory(dir); } catch { }
            configPath = Path.Combine(dir, "config.ini");
            port = 5088;
            token = null;
            try
            {
                if (File.Exists(configPath))
                {
                    foreach (string line in File.ReadAllLines(configPath))
                    {
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;
                        string k = line.Substring(0, eq).Trim();
                        string v = line.Substring(eq + 1).Trim();
                        if (k == "port") { int p; if (int.TryParse(v, out p) && p > 1024 && p < 65535) port = p; }
                        else if (k == "token" && v.Length >= 6) token = v;
                    }
                }
            }
            catch { }
            if (token == null)
            {
                token = RandomToken(8);
                try { File.WriteAllText(configPath, "port=" + port + "\r\ntoken=" + token + "\r\n"); } catch { }
            }
        }

        static string RandomToken(int len)
        {
            const string chars = "abcdefghjkmnpqrstuvwxyz23456789";
            byte[] rnd = new byte[len];
            using (System.Security.Cryptography.RNGCryptoServiceProvider rng = new System.Security.Cryptography.RNGCryptoServiceProvider())
            {
                rng.GetBytes(rnd);
            }
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < len; i++) sb.Append(chars[rnd[i] % chars.Length]);
            return sb.ToString();
        }

        static void RefreshLoop()
        {
            while (true)
            {
                Thread.Sleep(8000);
                try
                {
                    if (string.IsNullOrEmpty(teamsDir) || !Directory.Exists(teamsDir))
                    {
                        string d = TeamsStore.FindTeamsIndexedDbDir();
                        if (d != null)
                        {
                            teamsDir = d;
                            store = new TeamsStore(d);
                            store.Refresh();
                        }
                        else
                        {
                            store.Refresh();
                        }
                    }
                    else
                    {
                        store.Refresh();
                    }
                }
                catch { }
            }
        }

        static string GetLocalIPv4()
        {
            string fallback = null;
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    IPInterfaceProperties props = ni.GetIPProperties();
                    foreach (UnicastIPAddressInformation ua in props.UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        string ip = ua.Address.ToString();
                        if (fallback == null) fallback = ip;
                        bool hasGw = props.GatewayAddresses.Count > 0;
                        if (hasGw && !ip.StartsWith("169.254.")) return ip;
                    }
                }
            }
            catch { }
            return fallback ?? "127.0.0.1";
        }

        static void BuildUi()
        {
            form = new Form();
            form.Text = "TeamToPhone - Teams Sohbet Sunucusu";
            form.ClientSize = new Size(560, 320);
            form.FormBorderStyle = FormBorderStyle.FixedSingle;
            form.MaximizeBox = false;
            form.StartPosition = FormStartPosition.CenterScreen;
            form.Font = new Font("Segoe UI", 9.5f);

            lblStatus = new Label();
            lblStatus.Location = new Point(16, 14);
            lblStatus.Size = new Size(528, 44);
            lblStatus.Text = "Başlatılıyor...";
            form.Controls.Add(lblStatus);

            Label l1 = new Label();
            l1.Text = "Telefon uygulamasına girilecek adres (tarayıcıda da açılır):";
            l1.Location = new Point(16, 68);
            l1.Size = new Size(528, 20);
            form.Controls.Add(l1);

            txtUrl = new TextBox();
            txtUrl.Location = new Point(16, 90);
            txtUrl.Size = new Size(528, 24);
            txtUrl.ReadOnly = true;
            txtUrl.Font = new Font("Consolas", 11f, FontStyle.Bold);
            form.Controls.Add(txtUrl);

            Label l2 = new Label();
            l2.Text = "Giriş anahtarı (token):";
            l2.Location = new Point(16, 124);
            l2.Size = new Size(200, 20);
            form.Controls.Add(l2);

            txtToken = new TextBox();
            txtToken.Location = new Point(16, 146);
            txtToken.Size = new Size(150, 24);
            txtToken.ReadOnly = true;
            txtToken.Font = new Font("Consolas", 11f, FontStyle.Bold);
            form.Controls.Add(txtToken);

            Button btnCopy = new Button();
            btnCopy.Text = "Adresi Kopyala";
            btnCopy.Location = new Point(180, 145);
            btnCopy.Size = new Size(130, 27);
            btnCopy.Click += delegate
            {
                try { Clipboard.SetText(txtUrl.Text); } catch { }
            };
            form.Controls.Add(btnCopy);

            Button btnOpen = new Button();
            btnOpen.Text = "Tarayıcıda Aç";
            btnOpen.Location = new Point(318, 145);
            btnOpen.Size = new Size(120, 27);
            btnOpen.Click += delegate
            {
                try { System.Diagnostics.Process.Start(txtUrl.Text + "/?t=" + token); } catch { }
            };
            form.Controls.Add(btnOpen);

            Button btnRefresh = new Button();
            btnRefresh.Text = "Şimdi Yenile";
            btnRefresh.Location = new Point(446, 145);
            btnRefresh.Size = new Size(98, 27);
            btnRefresh.Click += delegate
            {
                ThreadPool.QueueUserWorkItem(delegate(object o) { try { store.Refresh(); } catch { } });
            };
            form.Controls.Add(btnRefresh);

            lblInfo = new Label();
            lblInfo.Location = new Point(16, 186);
            lblInfo.Size = new Size(528, 120);
            lblInfo.Text = "";
            form.Controls.Add(lblInfo);

            System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
            timer.Interval = 1500;
            timer.Tick += delegate { UpdateUi(); };
            timer.Start();
            UpdateUi();
        }

        static void UpdateUi()
        {
            try
            {
                Snapshot s = store.Current;
                string ip = GetLocalIPv4();
                string url = "http://" + ip + ":" + server.Port;
                txtUrl.Text = url;
                txtToken.Text = token;
                if (server.Running)
                {
                    lblStatus.Text = string.Format("Sunucu çalışıyor  •  {0} sohbet  •  {1} mesaj", s.Chats.Count, s.TotalMessages);
                }
                else
                {
                    lblStatus.Text = "Sunucu başlatılamadı: " + (server.StartError ?? "");
                }
                string info = "Son güncelleme: " + DateTime.Now.ToString("HH:mm:ss");
                info += "\r\nKaynak: Teams önbelleği (IndexedDB / WebView2)";
                if (string.IsNullOrEmpty(teamsDir)) info += "\r\nTeams veri klasörü henüz bulunamadı. Microsoft Teams'i açıp giriş yapın.";
                if (!string.IsNullOrEmpty(store.LastError)) info += "\r\nNot: " + store.LastError;
                info += "\r\n\r\nTelefon bilgisayarla aynı ağda (Wi-Fi) olmalı. İlk çalıştırmada Windows güvenlik duvarı sorarsa 'Özel ağlar' için izin verin.";
                lblInfo.Text = info;
            }
            catch { }
        }
    }
}
