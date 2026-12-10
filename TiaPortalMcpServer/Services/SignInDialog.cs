using System;
using System.Drawing;
using System.Globalization;
using System.Security;
using System.Threading;
using System.Windows.Forms;

namespace TiaPortalMcpServer.Services
{
    /// <summary>
    /// How the sign-in window was closed.
    /// </summary>
    public enum SignInOutcome
    {
        SignedIn,
        Cancelled,
        TimedOut,
        Failed
    }

    /// <summary>
    /// What the user entered in the sign-in window. The password is only in <see cref="Password"/>; dispose it after use.
    /// </summary>
    public sealed class SignInEntry : IDisposable
    {
        public SignInOutcome Outcome { get; set; }

        public string UserName { get; set; } = string.Empty;

        /// <summary>
        /// True for a global (UMC) user, false for a project user.
        /// </summary>
        public bool GlobalUser { get; set; }

        public SecureString? Password { get; set; }

        /// <summary>
        /// Why the window could not be shown, for <see cref="SignInOutcome.Failed"/>.
        /// </summary>
        public string Error { get; set; } = string.Empty;

        public void Dispose()
        {
            Password?.Dispose();
            Password = null;
        }
    }

    /// <summary>
    /// A Windows sign-in window the server shows on this computer when TIA Portal asks for the credentials of a protected
    /// project. What the user types goes to the caller only; nothing is stored, logged or sent through MCP.
    /// References no Siemens types.
    /// </summary>
    public sealed class SignInDialog : Form
    {
        private readonly TextBox _userName;
        private readonly TextBox _password;
        private readonly ComboBox _userType;
        private readonly Label _remaining;
        private readonly Button _ok;
        private readonly System.Windows.Forms.Timer _timer;
        private readonly DateTime _deadline;
        private bool _timedOut;

        private SignInDialog(string projectName, int attempt, int maxAttempts, TimeSpan timeout)
        {
            _deadline = DateTime.UtcNow + timeout;

            Text = "Sign in to TIA Portal project";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = true;
            TopMost = true;
            AutoScaleMode = AutoScaleMode.Font;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(12);

            var layout = new TableLayoutPanel
            {
                ColumnCount = 2,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Fill
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 280));

            var intro = attempt > 1
                ? $"TIA Portal did not accept the sign-in (attempt {attempt} of {maxAttempts}). Sign in again to open '{projectName}' as a reference project (read-only)."
                : $"The TIA Portal project '{projectName}' is protected. Sign in to open it as a reference project (read-only).";
            AddWide(layout, new Label { Text = intro, AutoSize = true, MaximumSize = new Size(420, 0), Margin = new Padding(0, 0, 0, 10) });

            _userType = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
            _userType.Items.Add("Project user");
            _userType.Items.Add("Global user (UMC)");
            _userType.SelectedIndex = 0;
            AddRow(layout, "User type:", _userType);

            _userName = new TextBox { Dock = DockStyle.Fill };
            _userName.TextChanged += (sender, args) => _ok!.Enabled = _userName.Text.Trim().Length > 0;
            AddRow(layout, "User name:", _userName);

            _password = new TextBox { Dock = DockStyle.Fill, UseSystemPasswordChar = true };
            AddRow(layout, "Password:", _password);

            AddWide(layout, new Label
            {
                Text = "What you enter here goes straight to TIA Portal. It is not stored, logged or sent to the AI assistant.",
                AutoSize = true,
                MaximumSize = new Size(420, 0),
                ForeColor = SystemColors.GrayText,
                Margin = new Padding(0, 10, 0, 0)
            });

            _remaining = new Label { AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(0, 6, 0, 0) };
            AddWide(layout, _remaining);

            _ok = new Button { Text = "Sign in", DialogResult = DialogResult.OK, Enabled = false, AutoSize = true };
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
            var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 10, 0, 0) };
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(_ok);
            AddWide(layout, buttons);

            Controls.Add(layout);
            AcceptButton = _ok;
            CancelButton = cancel;

            _timer = new System.Windows.Forms.Timer { Interval = 1000 };
            _timer.Tick += (sender, args) => Tick();
            UpdateRemaining();

            Shown += (sender, args) =>
            {
                _timer.Start();
                Activate();
                BringToFront();
                _userName.Focus();
            };
        }

        /// <summary>
        /// Shows the window on its own STA thread and waits until the user signs in, cancels or the time runs out.
        /// </summary>
        public static SignInEntry Ask(string projectName, int attempt, int maxAttempts, TimeSpan timeout)
        {
            var entry = new SignInEntry { Outcome = SignInOutcome.Failed };
            var thread = new Thread(() =>
            {
                try
                {
                    using (var dialog = new SignInDialog(projectName, attempt, maxAttempts, timeout))
                    {
                        var result = dialog.ShowDialog();
                        dialog._timer.Stop();
                        if (dialog._timedOut)
                        {
                            entry.Outcome = SignInOutcome.TimedOut;
                        }
                        else if (result == DialogResult.OK)
                        {
                            entry.Outcome = SignInOutcome.SignedIn;
                            entry.UserName = dialog._userName.Text.Trim();
                            entry.GlobalUser = dialog._userType.SelectedIndex == 1;
                            entry.Password = ToSecureString(dialog._password);
                        }
                        else
                        {
                            entry.Outcome = SignInOutcome.Cancelled;
                        }

                        dialog._password.Clear();
                    }
                }
                catch (Exception ex)
                {
                    entry.Outcome = SignInOutcome.Failed;
                    entry.Error = ex.Message;
                }
            })
            {
                IsBackground = true,
                Name = "TIA sign-in window"
            };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();

            // The window closes itself at the deadline; the margin only guards against a window that never returns.
            if (!thread.Join(timeout + TimeSpan.FromSeconds(30)))
            {
                entry.Outcome = SignInOutcome.TimedOut;
            }

            return entry;
        }

        /// <summary>
        /// "Closes in m:ss" for the time left.
        /// </summary>
        public static string FormatRemaining(TimeSpan remaining)
        {
            if (remaining < TimeSpan.Zero)
            {
                remaining = TimeSpan.Zero;
            }

            var seconds = (int)Math.Ceiling(remaining.TotalSeconds);
            return string.Format(CultureInfo.InvariantCulture, "Closes in {0}:{1:00}", seconds / 60, seconds % 60);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Dispose();
            }

            base.Dispose(disposing);
        }

        private void Tick()
        {
            if (DateTime.UtcNow >= _deadline)
            {
                _timer.Stop();
                _timedOut = true;
                DialogResult = DialogResult.Cancel;
                Close();
                return;
            }

            UpdateRemaining();
        }

        private void UpdateRemaining()
        {
            _remaining.Text = FormatRemaining(_deadline - DateTime.UtcNow);
        }

        private static SecureString ToSecureString(TextBox box)
        {
            var secure = new SecureString();
            foreach (var c in box.Text)
            {
                secure.AppendChar(c);
            }

            secure.MakeReadOnly();
            return secure;
        }

        private static void AddRow(TableLayoutPanel layout, string label, Control control)
        {
            layout.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 6, 8, 0) });
            layout.Controls.Add(control);
        }

        private static void AddWide(TableLayoutPanel layout, Control control)
        {
            layout.Controls.Add(control);
            layout.SetColumnSpan(control, 2);
        }
    }
}
