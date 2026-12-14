using System;
using System.Drawing;
using System.Windows.Forms;
using Yozh.Models;

namespace Yozh.UI
{
    /// <summary>Небольшое окно с ходом скачивания модели и кнопкой «Отмена».</summary>
    internal sealed class DownloadWindow : Form
    {
        private readonly Label statusLabel;
        private readonly ProgressBar bar;
        private bool allowClose;

        /// <summary>Пользователь нажал «Отмена» или закрыл окно.</summary>
        public event Action CancelRequested;

        public DownloadWindow(ModelInfo model)
        {
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = "Скачивание модели — Yozh";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            ClientSize = new Size(420, 130);

            var title = new Label();
            title.SetBounds(15, 12, 390, 22);
            title.Text = "Модель «" + model.Id + "» (" + model.SizeText + ")";

            bar = new ProgressBar();
            bar.SetBounds(15, 40, 390, 22);
            bar.Style = ProgressBarStyle.Marquee;   // пока размер неизвестен - бегущая полоса

            statusLabel = new Label();
            statusLabel.SetBounds(15, 68, 390, 20);
            statusLabel.Text = "Подключаюсь…";

            var cancel = new Button();
            cancel.SetBounds(315, 92, 90, 28);
            cancel.Text = "Отмена";
            cancel.Click += (s, e) => RaiseCancel();

            Controls.Add(title);
            Controls.Add(bar);
            Controls.Add(statusLabel);
            Controls.Add(cancel);
        }

        public void SetProgress(long done, long total)
        {
            if (IsDisposed) return;

            string doneText = (done / 1048576.0).ToString("0.0");
            if (total > 0)
            {
                if (bar.Style != ProgressBarStyle.Continuous) bar.Style = ProgressBarStyle.Continuous;
                bar.Value = (int)Math.Max(0, Math.Min(100, done * 100 / total));
                statusLabel.Text = doneText + " МБ из " + (total / 1048576.0).ToString("0.0") + " МБ";
            }
            else
            {
                statusLabel.Text = "Скачано " + doneText + " МБ";
            }
        }

        /// <summary>Закрывает окно без вопросов (скачивание закончилось).</summary>
        public void CloseNow()
        {
            allowClose = true;
            Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!allowClose)
            {
                e.Cancel = true;   // крестик - то же, что «Отмена»; окно закроет сама программа
                RaiseCancel();
            }
            base.OnFormClosing(e);
        }

        private void RaiseCancel()
        {
            statusLabel.Text = "Отменяю…";
            Action handler = CancelRequested;
            if (handler != null) handler();
        }
    }
}
