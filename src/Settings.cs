using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CodexSplash
{
    internal sealed class Settings : Form
    {
        private static readonly Color Ink = Color.FromArgb(27, 39, 44);
        private static readonly Color Muted = Color.FromArgb(83, 100, 108);
        private static readonly Color Green = Color.FromArgb(12, 107, 84);
        private static readonly Color Error = Color.FromArgb(175, 53, 30);
        private readonly Config original;
        private readonly string file;
        private string root;
        private readonly CheckBox enabled, skip, mute;
        private readonly NumericUpDown duration, fade, volume;
        private readonly ComboBox policy, target, placement;
        private readonly TextBox source;
        private readonly Label sourceInfo;

        public Settings(Config config, string configFile)
        {
            original = config;
            file = configFile;
            root = config.workshopRoot;
            Panel page = Page(this, "Codex Splash  ·  启动动画设置", 660, 524);
            Caption(page, "启动动画", 24, 13, 310, 43, 17, true);
            enabled = Check(page, "启用启动动画", 512, 20, 127, config.enabled);

            Panel media = Card(page, 67, 123);
            Caption(media, "动画来源", 18, 11, 200, 32, 11, true);
            ActionButton(media, "选择文件…", 360, 10, 104).Click += ChooseFile;
            ActionButton(media, "创意工坊…", 475, 10, 119).Click += ChooseWallpaper;
            source = Place(media, new TextBox { Text = config.media, BorderStyle = BorderStyle.FixedSingle,
                AccessibleName = "本地视频、项目文件或项目目录" }, 18, 53, 576, 27);
            sourceInfo = Caption(media, "", 18, 80, 576, 32, 9, false);
            source.TextChanged += delegate { SourceHint(); };
            source.Leave += delegate { InspectSource(); };
            InspectSource();
            AllowDrop = true;
            DragEnter += delegate(object sender, DragEventArgs e) {
                if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy;
            };
            DragDrop += delegate(object sender, DragEventArgs e) {
                var paths = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (paths != null && paths.Length != 0) SelectSource(paths[0]);
            };

            Panel play = Card(page, 202, 143);
            Caption(play, "播放方式", 18, 7, 260, 32, 11, true);
            policy = Choice(play, "播放方式", 18, 48, 128, "完整播放", "指定时长", "等窗口就绪");
            policy.SelectedIndex = config.untilReady ? 2 : config.durationSeconds == 0 ? 0 : 1;
            duration = Number(play, "播放秒数", 158, 48, 100, 0.1m, 86400,
                config.durationSeconds == 0 ? 4 : (decimal)config.durationSeconds, 1);
            Caption(play, "秒", 264, 45, 36, 30);
            Caption(play, "淡出", 388, 45, 46, 30);
            fade = Number(play, "淡出毫秒数", 441, 48, 98, 0, 3000, config.fadeMs, 0);
            fade.Increment = 50;
            Caption(play, "毫秒", 546, 45, 50, 30);
            duration.Enabled = policy.SelectedIndex == 1;
            policy.SelectedIndexChanged += delegate { duration.Enabled = policy.SelectedIndex == 1; };
            mute = Check(play, "静音", 18, 94, 70, config.mute);
            Caption(play, "音量", 101, 94, 49, 30);
            volume = Number(play, "音量百分比", 158, 97, 73, 0, 100, config.volume, 0);
            Caption(play, "%", 237, 94, 30, 30);
            volume.Enabled = !mute.Checked;
            mute.CheckedChanged += delegate { volume.Enabled = !mute.Checked; };
            placement = Choice(play, "显示范围", 286, 96, 143, "全屏", "居中大窗口", "匹配目标窗口");
            placement.SelectedIndex = config.matchWindow ? 2 : config.fullscreen ? 0 : 1;
            skip = Check(play, "Esc 或点击跳过", 441, 94, 161, config.allowSkip);

            Panel app = Card(page, 357, 93);
            Caption(app, "启动目标", 18, 12, 137, 32, 11, true);
            target = Choice(app, "启动目标", 158, 15, 436, "Codex 桌面版", "Codex CLI（新终端）");
            TargetConfig t = config.target;
            bool custom = (t.arguments != null && t.arguments.Length != 0) ||
                !string.IsNullOrEmpty(t.workingDirectory) || !string.IsNullOrEmpty(t.windowProcess);
            if (!custom && t.mode == "desktop" && t.command == TargetConfig.App) target.SelectedIndex = 0;
            else if (!custom && t.mode == "terminal" && t.command == "codex") target.SelectedIndex = 1;
            else
            {
                target.Items.Add("自定义  ·  " + t.command);
                target.SelectedIndex = 2;
            }
            Caption(app, "如需自定义命令、参数或工作目录，请编辑配置文件中的 target。", 18, 49, 577, 31, 9, false);
            Caption(page, "预览只播放动画，不会启动目标程序。", 24, 470, 348, 34, 9, false);
            ActionButton(page, "预览动画", 393, 470, 110).Click += delegate { Apply(true); };
            var save = ActionButton(page, "保存设置", 515, 470, 121, true);
            save.Click += delegate { Apply(false); };
            AcceptButton = save;
            ResumeLayout(true);
        }

        private string SourcePath { get { return source.Text.Trim().Trim('"'); } }

        private void SourceHint()
        {
            sourceInfo.ForeColor = Muted;
            sourceInfo.Text = "可拖入 MP4、WebM、MKV、MOV 或 Wallpaper Engine 的 project.json。";
        }

        private void InspectSource()
        {
            if (SourcePath.Length == 0) { SourceHint(); return; }
            try
            {
                string path = Media.Resolve(Config.Absolute(SourcePath, file));
                sourceInfo.Text = "可拖入文件替换   ·   " + Path.GetFileName(path);
                sourceInfo.ForeColor = Green;
            }
            catch (Exception e) { sourceInfo.Text = e.Message; sourceInfo.ForeColor = Error; }
        }

        private void SelectSource(string path)
        {
            source.Text = path;
            source.SelectionStart = path.Length;
            source.ScrollToCaret();
            InspectSource();
        }

        private void ChooseFile(object sender, EventArgs e)
        {
            using (var dialog = new OpenFileDialog {
                Title = "选择本地视频或 Wallpaper Engine 项目", RestoreDirectory = true,
                Filter = "视频与壁纸项目|*.mp4;*.webm;*.mkv;*.mov;*.m4v;*.avi;*.ts;*.m2ts;*.mpg;*.mpeg;*.wmv;project.json;*.pkg|所有文件|*.*"
            })
            {
                if (dialog.ShowDialog(this) == DialogResult.OK) SelectSource(dialog.FileName);
            }
        }

        private void ChooseWallpaper(object sender, EventArgs e)
        {
            using (var picker = new Workshop(root, file))
            {
                if (picker.ShowDialog(this) != DialogResult.OK) return;
                root = picker.Root;
                SelectSource(picker.Project);
            }
        }

        private void Apply(bool preview)
        {
            try
            {
                Config copy = original.Clone();
                copy.media = SourcePath;
                copy.workshopRoot = root;
                copy.enabled = preview || enabled.Checked;
                if (copy.enabled) Media.Resolve(Config.Absolute(copy.media, file));
                copy.untilReady = policy.SelectedIndex == 2;
                if (!copy.untilReady) copy.durationSeconds = policy.SelectedIndex == 0 ? 0 : (double)duration.Value;
                copy.fadeMs = (int)fade.Value;
                copy.mute = mute.Checked;
                copy.volume = (int)volume.Value;
                copy.matchWindow = placement.SelectedIndex == 2;
                if (!copy.matchWindow) copy.fullscreen = placement.SelectedIndex == 0;
                copy.allowSkip = skip.Checked;
                if (target.SelectedIndex != 2)
                {
                    bool desktop = target.SelectedIndex == 0;
                    copy.target = desktop ? new TargetConfig() : new TargetConfig { mode = "terminal", command = "codex" };
                }
                if (preview) Program.Preview(copy, file);
                else { copy.Save(file); DialogResult = DialogResult.OK; Close(); }
            }
            catch (Exception e)
            {
                MessageBox.Show(this, e.Message, preview ? "无法预览" : "无法保存设置",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private sealed class Workshop : Form
        {
            private readonly string file;
            private readonly TextBox path;
            private readonly Button browse, scan, use;
            private readonly ListView projects;
            private readonly Label status;
            public string Root { get; private set; }
            public string Project { get; private set; }

            public Workshop(string root, string configFile)
            {
                file = configFile;
                Panel page = Page(this, "Wallpaper Engine  ·  创意工坊", 660, 485);
                StartPosition = FormStartPosition.CenterParent;
                Caption(page, "视频壁纸", 24, 12, 210, 43, 16, true);
                Caption(page, "留空自动查找 Steam，或指定 431960 / 单个壁纸目录。", 267, 20, 369, 31, 9, false);
                path = Place(page, new TextBox { Text = root, BorderStyle = BorderStyle.FixedSingle,
                    AccessibleName = "Steam 库或创意工坊目录" }, 24, 67, 408, 29);
                browse = ActionButton(page, "选目录…", 442, 62, 96);
                browse.Click += delegate {
                    using (var folder = new FolderBrowserDialog {
                        Description = "选择 Steam 库、431960 或壁纸项目目录", ShowNewFolderButton = false
                    })
                    {
                        if (folder.ShowDialog(this) != DialogResult.OK) return;
                        path.Text = folder.SelectedPath;
                        Scan();
                    }
                };
                scan = ActionButton(page, "扫描", 548, 62, 88);
                scan.Click += delegate { Scan(); };
                projects = Place(page, new ListView {
                    View = View.Details, BorderStyle = BorderStyle.FixedSingle, FullRowSelect = true,
                    MultiSelect = false, HideSelection = false, ShowItemToolTips = true, AccessibleName = "壁纸列表"
                }, 24, 113, 612, 294);
                projects.Columns.Add("壁纸");
                projects.Columns.Add("视频文件 / 提示");
                projects.SelectedIndexChanged += delegate { use.Enabled = Selected != null && Selected.Error == null; };
                projects.ItemActivate += delegate { if (use.Enabled) use.PerformClick(); };
                status = Caption(page, "", 24, 419, 456, 52, 9, false);
                use = ActionButton(page, "使用此壁纸", 496, 431, 140, true);
                use.EnabledChanged += delegate {
                    use.BackColor = use.Enabled ? Green : Color.FromArgb(218, 228, 226);
                    use.FlatAppearance.BorderColor = use.BackColor;
                };
                use.Enabled = false;
                use.Click += delegate { Project = Selected.Project; DialogResult = DialogResult.OK; };
                path.TextChanged += delegate {
                    projects.Items.Clear();
                    use.Enabled = false;
                    status.Text = "目录已变更，请重新扫描。";
                };
                path.KeyDown += delegate(object sender, KeyEventArgs e) {
                    if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Scan(); }
                };
                Shown += delegate {
                    int width = projects.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 4;
                    projects.Columns[0].Width = width * 2 / 5;
                    projects.Columns[1].Width = width - projects.Columns[0].Width;
                    Scan();
                };
                ResumeLayout(true);
            }

            private Wallpaper Selected
            {
                get { return projects.SelectedItems.Count == 0 ? null : (Wallpaper)projects.SelectedItems[0].Tag; }
            }

            private async void Scan()
            {
                if (!scan.Enabled) return;
                use.Enabled = scan.Enabled = browse.Enabled = path.Enabled = false;
                projects.Items.Clear();
                status.Text = "正在读取创意工坊项目…";
                status.ForeColor = Muted;
                try
                {
                    Root = path.Text.Trim().Trim('"');
                    string folder = Root.Length == 0 ? null : Config.Absolute(Root, file);
                    var items = await Task.Run(() => Media.Scan(folder).OrderBy(w => w.Error != null)
                        .ThenBy(w => w.Title, StringComparer.CurrentCultureIgnoreCase).ToArray());
                    if (IsDisposed || Disposing) return;
                    var rows = new List<ListViewItem>(items.Length);
                    int available = 0;
                    foreach (Wallpaper item in items)
                    {
                        if (item.Error == null) available++;
                        var row = new ListViewItem(item.Title) { Tag = item, ToolTipText = item.Error ?? item.Project };
                        row.SubItems.Add(item.Error ?? Path.GetFileName(item.Video));
                        if (item.Error != null) row.ForeColor = Muted;
                        rows.Add(row);
                    }
                    projects.Items.AddRange(rows.ToArray());
                    status.Text = items.Length == 0 ? "未找到壁纸，请检查目录，或直接选择本地视频。"
                        : string.Format("共 {0} 个项目，{1} 个可用。双击视频壁纸即可选择。", items.Length, available);
                }
                catch (Exception e)
                {
                    if (!IsDisposed) { status.Text = e.Message; status.ForeColor = Error; }
                }
                finally { if (!IsDisposed) scan.Enabled = browse.Enabled = path.Enabled = true; }
            }
        }

        // Lay out in 96-DPI units. A scrollable page keeps every control reachable on small displays.
        private static Panel Page(Form form, string title, int w, int h)
        {
            form.SuspendLayout();
            form.AutoScaleDimensions = new SizeF(96, 96);
            form.AutoScaleMode = AutoScaleMode.Dpi;
            form.Text = title;
            form.Font = new Font("Microsoft YaHei UI", 10);
            form.ForeColor = Ink;
            form.BackColor = Color.FromArgb(243, 246, 247);
            form.FormBorderStyle = FormBorderStyle.FixedSingle;
            form.MaximizeBox = false;
            form.ShowIcon = false;
            form.AutoScroll = true;
            form.StartPosition = FormStartPosition.CenterScreen;
            form.ClientSize = new Size(w, h);
            form.KeyPreview = true;
            form.KeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.KeyCode == Keys.Escape && !(form.ActiveControl is ComboBox && ((ComboBox)form.ActiveControl).DroppedDown))
                { e.SuppressKeyPress = true; form.Close(); }
            };
            form.Load += delegate {
                var area = Screen.FromControl(form).WorkingArea;
                form.Size = new Size(Math.Min(form.Width, area.Width), Math.Min(form.Height, area.Height));
            };
            return Place(form, new Panel(), 0, 0, w, h);
        }

        private static T Place<T>(Control parent, T control, int x, int y, int w, int h) where T : Control
        {
            parent.Controls.Add(control);
            control.SetBounds(x, y, w, h);
            return control;
        }

        private static Panel Card(Panel page, int y, int height)
        {
            return Place(page, new Panel { BackColor = Color.White }, 24, y, 612, height);
        }

        private static Label Caption(Control parent, string text, int x, int y, int w, int h,
            int size = 10, bool bold = false)
        {
            return Place(parent, new Label {
                Text = text, AutoEllipsis = true, UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = bold ? Ink : Muted, Font = new Font(parent.Font.FontFamily, size, bold ? FontStyle.Bold : FontStyle.Regular)
            }, x, y, w, h);
        }

        private static Button ActionButton(Control parent, string text, int x, int y, int width, bool primary = false)
        {
            var button = new Button { Text = text, FlatStyle = FlatStyle.Flat,
                BackColor = primary ? Green : Color.White, ForeColor = primary ? Color.White : Ink,
                Cursor = Cursors.Hand };
            button.FlatAppearance.BorderColor = primary ? Green : Color.FromArgb(195, 206, 209);
            button.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(9, 88, 72) : Color.FromArgb(232, 244, 240);
            return Place(parent, button, x, y, width, 34);
        }

        private static CheckBox Check(Control parent, string text, int x, int y, int width, bool value)
        {
            return Place(parent, new CheckBox { Text = text, Checked = value }, x, y, width, 30);
        }

        private static ComboBox Choice(Control parent, string name, int x, int y, int width, params string[] items)
        {
            var list = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = name };
            list.Items.AddRange(items);
            return Place(parent, list, x, y, width, 28);
        }

        private static NumericUpDown Number(Control parent, string name, int x, int y, int width, decimal min,
            decimal max, decimal value, int precision)
        {
            return Place(parent, new NumericUpDown { Minimum = min, Maximum = max, DecimalPlaces = precision,
                Increment = precision == 0 ? 1 : 0.1m, Value = value, AccessibleName = name }, x, y, width, 27);
        }
    }
}
