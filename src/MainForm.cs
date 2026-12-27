using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace QueensDomainOneTouch
{
    class MainForm : Form
    {
        readonly TextBox path = new TextBox { Dock = DockStyle.Fill, AccessibleName = "게임 폴더" };
        readonly Button browse = new Button { Text = "찾아보기...", AutoSize = true };
        readonly Button detect = new Button { Text = "자동 찾기", AutoSize = true };
        readonly Label found = new Label { AutoSize = true };
        readonly CheckBox korean = new CheckBox { Text = "한글패치 (한글패치스튜디오)", AutoSize = true };
        readonly CheckBox coop = new CheckBox { Text = "코옵 모드 (Co-op Anything, 원작 Mangolotis)", AutoSize = true };
        readonly CheckBox share = new CheckBox { Text = "공유 애드온 시험판: 경험치, 소모품, 돈, 상자 열쇠도 함께 (위 둘 다 필요)", AutoSize = true };
        readonly Button install = new Button { Text = "한 번에 설치", Dock = DockStyle.Fill };
        readonly ProgressBar bar = new ProgressBar { Dock = DockStyle.Fill };
        readonly TextBox output = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, AccessibleName = "진행 내용" };
        bool busy;

        public MainForm(string startPath, bool withKorean, bool withCoop, bool withShare, bool startNow)
        {
            Text = "퀸즈 도메인 원터치 설치";
            Font = new Font("맑은 고딕", 9f);
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(640, 456);
            MinimumSize = new Size(520, 426);
            StartPosition = FormStartPosition.CenterScreen;
            install.Font = new Font(Font.FontFamily, 12f, FontStyle.Bold);
            korean.Checked = withKorean;
            coop.Checked = withCoop;
            share.Checked = withShare;

            BuildLayout();

            path.TextChanged += (s, e) => UpdateState();
            korean.CheckedChanged += (s, e) => UpdateState();
            coop.CheckedChanged += (s, e) => UpdateState();
            share.CheckedChanged += (s, e) => UpdateState();
            browse.Click += (s, e) => Browse();
            detect.Click += (s, e) => Detect();
            install.Click += async (s, e) => await Install();
            FormClosing += OnClosingWhileBusy;
            Shown += async (s, e) =>
            {
                if (startNow && install.Enabled) await Install();
            };

            if (startPath != null) path.Text = startPath;
            else Detect();
            UpdateState();
        }

        void BuildLayout()
        {
            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 9, Padding = new Padding(14) };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            for (var i = 0; i < 6; i++) grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            path.Margin = new Padding(3, 5, 3, 3);
            found.Margin = new Padding(3, 2, 3, 12);
            share.Margin = new Padding(3, 3, 3, 10);
            output.BackColor = SystemColors.Window;

            grid.Controls.Add(new Label { Text = "게임 폴더", AutoSize = true }, 0, 0);
            grid.Controls.Add(path, 0, 1);
            grid.Controls.Add(browse, 1, 1);
            grid.Controls.Add(detect, 2, 1);
            AddWide(grid, found, 2);
            AddWide(grid, korean, 3);
            AddWide(grid, coop, 4);
            AddWide(grid, share, 5);
            AddWide(grid, install, 6);
            AddWide(grid, bar, 7);
            AddWide(grid, output, 8);
            Controls.Add(grid);
            ActiveControl = install;
        }

        static void AddWide(TableLayoutPanel grid, Control c, int row)
        {
            grid.Controls.Add(c, 0, row);
            grid.SetColumnSpan(c, 3);
        }

        void Detect()
        {
            var dir = GameLocator.Find();
            if (dir != null) path.Text = dir;
            else Log("게임 폴더를 자동으로 찾지 못했습니다. [찾아보기]로 QueensDomain.exe를 골라 주세요.");
        }

        void Browse()
        {
            using (var dialog = new OpenFileDialog
            {
                Title = "게임 폴더 안의 QueensDomain.exe를 골라 주세요",
                Filter = "QueensDomain 실행 파일|QueensDomain*.exe",
                CheckFileExists = true,
            })
            {
                var current = GameLocator.Normalize(path.Text);
                if (current != null) dialog.InitialDirectory = current;
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    path.Text = GameLocator.Normalize(dialog.FileName) ?? Path.GetDirectoryName(dialog.FileName);
            }
        }

        void UpdateState()
        {
            var dir = GameLocator.Normalize(path.Text);
            found.Text = dir == null ? "이 위치에서 게임을 찾을 수 없습니다. 경로를 직접 고르거나 입력해 주세요."
                : string.Equals(dir, path.Text.Trim(), StringComparison.OrdinalIgnoreCase) ? "게임을 확인했습니다."
                : "게임을 확인했습니다: " + dir;
            found.ForeColor = dir == null ? Color.Firebrick : Color.SeaGreen;
            install.Enabled = !busy && dir != null && (korean.Checked || coop.Checked || share.Checked);
            path.Enabled = browse.Enabled = detect.Enabled = korean.Enabled = coop.Enabled = share.Enabled = !busy;
        }

        async Task Install()
        {
            var dir = GameLocator.Normalize(path.Text);
            var withKorean = korean.Checked;
            var withCoop = coop.Checked;
            var withShare = share.Checked;
            busy = true;
            UpdateState();
            output.Clear();
            bar.Value = 0;

            var log = new Progress<string>(Log);
            var progress = new Progress<int>(v => bar.Value = Math.Max(0, Math.Min(100, v)));
            Exception error = null;
            try
            {
                await Task.Run(() => new Installer(dir, ((IProgress<string>)log).Report, ((IProgress<int>)progress).Report).Run(withKorean, withCoop, withShare));
            }
            catch (Exception e) { error = e; }

            busy = false;
            UpdateState();

            if (error == null)
            {
                // 막대는 늘어날 때만 천천히 움직이므로, 넘겼다 되돌려 바로 다 찬 상태로 만든다
                bar.Maximum = 101;
                bar.Value = 101;
                bar.Value = 100;
                bar.Maximum = 100;
                Log("");
                Log("모두 끝났습니다. 스팀에서 게임을 실행하세요.");
                if (withCoop) Log("코옵: 메인 메뉴의 Co-op에서 로비를 만들고 스팀 친구를 초대합니다. 같이 하는 사람 모두 이 모드가 필요합니다.");
                if (withShare) Log("공유 애드온: 같이 하는 사람 모두 설치해야 서로 나눠집니다.");
                MessageBox.Show(this, "설치가 끝났습니다.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else if (error is NeedAdminException) RestartAsAdmin(dir, withKorean, withCoop, withShare);
            else
            {
                bar.Value = 0;
                var message = error is SetupException ? error.Message : "예상하지 못한 오류로 멈췄습니다. " + error.Message;
                Log(message.Replace("\n", Environment.NewLine));
                MessageBox.Show(this, message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        void RestartAsAdmin(string dir, bool withKorean, bool withCoop, bool withShare)
        {
            Log("이 폴더에 설치하려면 관리자 권한이 필요합니다.");
            var answer = MessageBox.Show(this, "이 폴더에 설치하려면 관리자 권한이 필요합니다.\n관리자 권한으로 다시 실행할까요?", Text,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer != DialogResult.Yes) return;

            var args = $"--path \"{dir.TrimEnd('\\')}\" --start" + (withKorean ? "" : " --no-korean") + (withCoop ? "" : " --no-coop")
                     + (withShare ? "" : " --no-share");
            try
            {
                Process.Start(new ProcessStartInfo(Application.ExecutablePath, args) { Verb = "runas", UseShellExecute = true })?.Dispose();
                Close();
            }
            catch (Win32Exception) { Log("관리자 권한 실행을 취소했습니다."); }
        }

        void OnClosingWhileBusy(object sender, FormClosingEventArgs e)
        {
            if (!busy || e.CloseReason != CloseReason.UserClosing) return;
            e.Cancel = true;
            Log("설치 중에는 닫을 수 없습니다. 잠시만 기다려 주세요.");
        }

        void Log(string line) => output.AppendText(line + Environment.NewLine);
    }
}
