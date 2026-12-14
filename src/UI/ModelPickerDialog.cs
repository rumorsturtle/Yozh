using System;
using System.Drawing;
using System.Windows.Forms;
using Yozh.Models;

namespace Yozh.UI
{
    /// <summary>Окно «Установить модель»: список всех моделей, выбор и кнопка «Скачать».</summary>
    internal sealed class ModelPickerDialog : Form
    {
        private readonly ListBox list;
        private readonly Button downloadButton;

        /// <summary>Выбранная модель; имеет смысл, если окно закрыто с результатом OK.</summary>
        public ModelInfo Selected { get; private set; }

        public ModelPickerDialog(bool firstRun)
        {
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = "Установить модель — Yozh";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            ClientSize = new Size(560, 345);

            var info = new Label();
            info.SetBounds(15, 12, 530, 130);
            info.Text = (firstRun ? "Для работы нужна модель распознавания речи. Выберите одну; позже можно добавить другие.\r\n" : "") +
                        "Чем больше модель, тем точнее текст, но тем больше она занимает места и медленнее работает " +
                        "(особенно на процессоре). Если не уверены, берите small.\r\n" +
                        "Модель скачивается один раз с сайта huggingface.co. Ваш голос никуда не отправляется: " +
                        "распознавание идёт на этом компьютере.";

            list = new ListBox();
            list.SetBounds(15, 148, 530, 140);
            list.IntegralHeight = false;

            int recommendedIndex = 0;
            for (int i = 0; i < ModelCatalog.All.Length; i++)
            {
                ModelInfo model = ModelCatalog.All[i];
                bool installed = ModelStore.IsInstalled(model);
                list.Items.Add(model.Id + "   " + model.SizeText + "   —   " + model.Description +
                               (installed ? "   [уже установлена]" : ""));
                if (model.Id == ModelCatalog.RecommendedId) recommendedIndex = i;
            }

            downloadButton = new Button();
            downloadButton.SetBounds(335, 300, 120, 30);
            downloadButton.Text = "Скачать";
            downloadButton.Click += (s, e) => Confirm();

            var closeButton = new Button();
            closeButton.SetBounds(465, 300, 80, 30);
            closeButton.Text = firstRun ? "Позже" : "Закрыть";
            closeButton.Click += (s, e) => { DialogResult = DialogResult.Cancel; };

            list.SelectedIndexChanged += (s, e) => UpdateButton();
            list.DoubleClick += (s, e) => Confirm();

            Controls.Add(info);
            Controls.Add(list);
            Controls.Add(downloadButton);
            Controls.Add(closeButton);

            list.SelectedIndex = recommendedIndex;
            UpdateButton();
        }

        private ModelInfo Current()
        {
            int index = list.SelectedIndex;
            return index >= 0 && index < ModelCatalog.All.Length ? ModelCatalog.All[index] : null;
        }

        private void UpdateButton()
        {
            ModelInfo model = Current();
            downloadButton.Enabled = model != null && !ModelStore.IsInstalled(model);
        }

        private void Confirm()
        {
            ModelInfo model = Current();
            if (model == null || ModelStore.IsInstalled(model)) return;
            Selected = model;
            DialogResult = DialogResult.OK;
        }
    }
}
