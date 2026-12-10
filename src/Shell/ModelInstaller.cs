using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Yozh.Core;
using Yozh.Models;
using Yozh.UI;

namespace Yozh.Shell
{
    /// <summary>Выбор модели в окне, скачивание с окном хода работы, выбор скачанной моделью.</summary>
    internal sealed class ModelInstaller : IDisposable
    {
        private readonly AppSettings settings;
        private readonly Action<string, bool> notify;
        private readonly Func<string> howToUse;

        private DownloadWindow window;
        private CancellationTokenSource cancel;

        public ModelInstaller(AppSettings settings, Action<string, bool> notify, Func<string> howToUse)
        {
            this.settings = settings;
            this.notify = notify;
            this.howToUse = howToUse;
        }

        /// <summary>Показывает окно выбора модели и начинает скачивание выбранной.</summary>
        public void ShowPicker(bool firstRun)
        {
            ModelInfo chosen = null;
            try
            {
                using (var dialog = new ModelPickerDialog(firstRun))
                {
                    if (dialog.ShowDialog() == DialogResult.OK) chosen = dialog.Selected;
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
            }

            if (chosen != null)
                _ = InstallAsync(chosen);
            else if (firstRun)
                notify("Без модели диктовка не работает. Откройте меню значка → «Установить модель…».", true);
        }

        public async Task InstallAsync(ModelInfo model)
        {
            if (window != null)
            {
                notify("Скачивание уже идёт. Дождитесь его окончания или отмените.", true);
                window.Activate();
                return;
            }

            var source = new CancellationTokenSource();
            var progressWindow = new DownloadWindow(model);
            cancel = source;
            window = progressWindow;
            progressWindow.CancelRequested += () => { try { source.Cancel(); } catch (ObjectDisposedException) { } };
            progressWindow.Show();

            try
            {
                await ModelDownloader.DownloadAsync(model, progressWindow.SetProgress, source.Token);

                ModelInfo active = ModelCatalog.Find(settings.ActiveModel);
                if (active == null || !ModelStore.IsInstalled(active))
                {
                    settings.ActiveModel = model.Id;
                    settings.Save();
                    notify("Модель «" + model.Id + "» установлена и выбрана. " + howToUse(), false);
                }
                else
                {
                    notify("Модель «" + model.Id + "» установлена. Выбрать её можно в меню «Модель».", false);
                }
            }
            catch (OperationCanceledException)
            {
                notify("Скачивание отменено. Начатое сохранено: при следующей попытке оно продолжится.", false);
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
                notify("Не удалось скачать модель: " + ex.Message + " Проверьте интернет и повторите; " +
                       "скачанное ранее сохранено и не потеряется.", true);
            }
            finally
            {
                window = null;
                cancel = null;
                progressWindow.CloseNow();
                progressWindow.Dispose();
                source.Dispose();
            }
        }

        /// <summary>Прерывает скачивание (выход из программы).</summary>
        public void Dispose()
        {
            CancellationTokenSource running = cancel;
            if (running == null) return;
            try
            {
                running.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // уже закончилось
            }
        }
    }
}
