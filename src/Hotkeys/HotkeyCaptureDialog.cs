using System.Drawing;
using System.Windows.Forms;
using Yozh.Interop;

namespace Yozh.Hotkeys
{
    /// <summary>Окно «нажмите нужную клавишу или сочетание».</summary>
    internal sealed class HotkeyCaptureDialog : Form
    {
        private readonly Label pressedLabel;
        private readonly Label warningLabel;
        private readonly Button saveButton;
        private readonly Font bigFont;
        private HotkeySpec pending;

        /// <summary>Выбранная клавиша; имеет смысл, если окно закрыто с результатом OK.</summary>
        public HotkeySpec Result
        {
            get { return pending; }
        }

        public HotkeyCaptureDialog()
        {
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = "Своя клавиша — Yozh";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            TopMost = true;
            ClientSize = new Size(440, 215);

            var info = new Label();
            info.SetBounds(15, 12, 410, 70);
            info.Text = "Нажмите клавишу или сочетание (Ctrl / Alt / Shift + клавиша), которое будет запускать запись голоса.\r\n" +
                        "Одиночные буквы и цифры брать нельзя: они перестанут печататься. Подойдут F-клавиши, Pause, Ё и т.п.";

            bigFont = new Font("Segoe UI", 13F, FontStyle.Bold, GraphicsUnit.Point);
            pressedLabel = new Label();
            pressedLabel.SetBounds(15, 90, 410, 30);
            pressedLabel.Font = bigFont;
            pressedLabel.Text = "Нажато: —";

            warningLabel = new Label();
            warningLabel.SetBounds(15, 125, 410, 36);
            warningLabel.ForeColor = Color.Firebrick;

            saveButton = new Button();
            saveButton.SetBounds(225, 170, 100, 30);
            saveButton.Text = "Сохранить";
            saveButton.Enabled = false;
            saveButton.TabStop = false;
            saveButton.Click += (s, e) => Confirm();

            var cancelButton = new Button();
            cancelButton.SetBounds(335, 170, 90, 30);
            cancelButton.Text = "Отмена";
            cancelButton.TabStop = false;
            cancelButton.Click += (s, e) => { DialogResult = DialogResult.Cancel; };

            Controls.Add(info);
            Controls.Add(pressedLabel);
            Controls.Add(warningLabel);
            Controls.Add(saveButton);
            Controls.Add(cancelButton);
        }

        private void Confirm()
        {
            if (pending != null) DialogResult = DialogResult.OK;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            Keys mods = keyData & Keys.Modifiers;

            // Нажат только модификатор: ждём основную клавишу.
            if (key == Keys.None || key == Keys.ControlKey || key == Keys.ShiftKey || key == Keys.Menu ||
                key == Keys.LWin || key == Keys.RWin)
                return true;

            if (key == Keys.Escape && mods == Keys.None)
            {
                DialogResult = DialogResult.Cancel;
                return true;
            }

            if (key == Keys.Enter && mods == Keys.None)
            {
                Confirm();
                return true;
            }

            bool hasCtrlOrAlt = (mods & (Keys.Control | Keys.Alt)) != 0;
            if (!hasCtrlOrAlt && HotkeySpec.NeedsModifier(key))
            {
                warningLabel.Text = "Эту клавишу нельзя назначить без Ctrl или Alt: она перестанет печататься. Выберите другую.";
                return true;
            }

            uint modifiers = 0;
            if ((mods & Keys.Control) != 0) modifiers |= Win32.MOD_CONTROL;
            if ((mods & Keys.Alt) != 0) modifiers |= Win32.MOD_ALT;
            if ((mods & Keys.Shift) != 0) modifiers |= Win32.MOD_SHIFT;

            pending = new HotkeySpec(modifiers, (uint)key);
            pressedLabel.Text = "Нажато: " + pending;
            warningLabel.Text = "";
            saveButton.Enabled = true;
            return true;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) bigFont.Dispose();
            base.Dispose(disposing);
        }
    }
}
