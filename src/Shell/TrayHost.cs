using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Yozh.Audio;
using Yozh.Core;
using Yozh.Hotkeys;
using Yozh.Models;
using Yozh.UI;
using Timer = System.Windows.Forms.Timer;

namespace Yozh.Shell
{
    /// <summary>
    /// «Оболочка» программы: значок в трее, меню, горячая клавиша, пауза, выход и установка моделей.
    /// Саму диктовку выполняет DictationWorkflow.
    /// </summary>
    internal sealed class TrayHost : ApplicationContext
    {
        private readonly AppSettings settings;
        private readonly HotkeyListener hotkeys;
        private readonly DictationWorkflow workflow;
        private readonly Icon iconIdle;
        private readonly Icon iconRecording;
        private readonly Icon iconBusy;
        private readonly NotifyIcon tray;
        private readonly ContextMenuStrip menu;
        private readonly List<ToolStripMenuItem> hotkeyItems = new List<ToolStripMenuItem>();
        private readonly List<ToolStripMenuItem> modeItems = new List<ToolStripMenuItem>();
        private readonly Timer startupTimer = new Timer();

        private ToolStripMenuItem modelMenu;
        private ToolStripMenuItem installItem;
        private ToolStripMenuItem micMenu;
        private ToolStripMenuItem pauseItem;

        private DownloadWindow downloadWindow;
        private CancellationTokenSource downloadCancel;

        private bool paused;
        private bool cleanedUp;

        public TrayHost()
        {
            settings = AppSettings.Load();
            workflow = new DictationWorkflow(settings, Notify, OnStateChanged);

            hotkeys = new HotkeyListener();
            hotkeys.Pressed += OnHotkeyPressed;

            iconIdle = TrayIcons.Idle();
            iconRecording = TrayIcons.Recording();
            iconBusy = TrayIcons.Busy();

            menu = BuildMenu();
            tray = new NotifyIcon();
            tray.Icon = iconIdle;
            tray.Text = IdleTitle();
            tray.ContextMenuStrip = menu;
            tray.MouseDoubleClick += (s, e) => { if (e.Button == MouseButtons.Left) TogglePause(); };
            tray.Visible = true;

            RegisterCurrentHotkey(false);

            // Первый запуск: моделей нет - сразу предлагаем выбрать. Откладываем, чтобы окно открылось
            // уже при работающем цикле сообщений.
            startupTimer.Interval = 600;
            startupTimer.Tick += (s, e) => OnStartup();
            startupTimer.Start();
        }

        private void OnStartup()
        {
            startupTimer.Stop();

            if (ModelStore.Installed().Count == 0)
            {
                OpenModelPicker(true);
                return;
            }

            // Выбранной модели нет или она пропала - берём первую из установленных.
            ModelInfo active = ModelCatalog.Find(settings.ActiveModel);
            if (active == null || !ModelStore.IsInstalled(active))
            {
                settings.ActiveModel = ModelStore.Installed()[0].Id;
                settings.Save();
            }
            Notify(HowToUse(), false);
        }

        // ---------- Горячая клавиша ----------

        private void OnHotkeyPressed()
        {
            if (!paused) workflow.OnHotkey();
        }

        private bool RegisterCurrentHotkey(bool quiet)
        {
            if (paused) return true;
            if (hotkeys.Register(settings.Hotkey)) return true;

            if (!quiet)
                Notify("Не удалось занять клавишу " + settings.Hotkey + ": возможно, её уже использует другая программа. " +
                       "Выберите другую в меню значка («Кнопка»).", true);
            return false;
        }

        /// <summary>Пробует назначить клавишу; при неудаче возвращает прежнюю.</summary>
        private bool TryApplyHotkey(HotkeySpec spec)
        {
            HotkeySpec previous = settings.Hotkey;
            settings.Hotkey = spec;

            if (RegisterCurrentHotkey(true))
            {
                settings.Save();
                return true;
            }

            settings.Hotkey = previous;
            RegisterCurrentHotkey(true);
            return false;
        }

        private void OnPresetHotkeyClicked(HotkeySpec spec)
        {
            if (!TryApplyHotkey(spec))
                Notify("Клавиша " + spec + " занята другой программой. Оставлена прежняя.", true);
            UpdateHotkeyMenu();
        }

        private void OnCustomHotkeyClicked()
        {
            hotkeys.Unregister();   // пока окно ждёт нажатие, текущая клавиша не должна срабатывать

            HotkeySpec chosen = null;
            try
            {
                using (var dialog = new HotkeyCaptureDialog())
                {
                    if (dialog.ShowDialog() == DialogResult.OK) chosen = dialog.Result;
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
            }

            if (chosen == null)
                RegisterCurrentHotkey(false);
            else if (!TryApplyHotkey(chosen))
                Notify("Сочетание " + chosen + " занято другой программой или системой. Оставлено прежнее.", true);

            UpdateHotkeyMenu();
        }

        // ---------- Меню ----------

        private ContextMenuStrip BuildMenu()
        {
            var result = new ContextMenuStrip();

            modelMenu = new ToolStripMenuItem("Модель");
            modelMenu.DropDownOpening += (s, e) => RebuildModelMenu();
            RebuildModelMenu();   // заранее, чтобы у пункта были вложенные элементы и он раскрывался
            result.Items.Add(modelMenu);

            installItem = new ToolStripMenuItem("Установить модель…");
            installItem.Click += (s, e) => OpenModelPicker(false);
            result.Items.Add(installItem);

            var folderItem = new ToolStripMenuItem("Открыть папку с моделями");
            folderItem.Click += (s, e) => OpenFolder(AppPaths.ModelsDir);
            result.Items.Add(folderItem);

            result.Items.Add(new ToolStripSeparator());

            micMenu = new ToolStripMenuItem("Микрофон");
            micMenu.DropDownOpening += (s, e) => RebuildMicMenu();
            RebuildMicMenu();
            result.Items.Add(micMenu);

            result.Items.Add(BuildModeMenu());
            result.Items.Add(BuildHotkeyMenu());
            result.Items.Add(BuildLanguageMenu());

            var gpuItem = new ToolStripMenuItem("Ускорение видеокартой (после перезапуска)");
            gpuItem.CheckOnClick = true;
            gpuItem.Checked = settings.UseGpu;
            gpuItem.CheckedChanged += (s, e) =>
            {
                settings.UseGpu = gpuItem.Checked;
                settings.Save();
                Notify("Изменение вступит в силу после перезапуска Ёж (Выход, затем запустить снова).", false);
            };
            result.Items.Add(gpuItem);

            result.Items.Add(new ToolStripSeparator());

            pauseItem = new ToolStripMenuItem("Пауза");
            pauseItem.Click += (s, e) => TogglePause();
            result.Items.Add(pauseItem);

            var exitItem = new ToolStripMenuItem("Выход");
            exitItem.Click += (s, e) => ExitApplication();
            result.Items.Add(exitItem);

            result.Opening += (s, e) => installItem.Visible = ModelStore.NotInstalled().Count > 0;
            installItem.Visible = ModelStore.NotInstalled().Count > 0;
            return result;
        }

        /// <summary>Очищает подменю и освобождает старые пункты.</summary>
        private static void ClearItems(ToolStripMenuItem root)
        {
            var old = new ToolStripItem[root.DropDownItems.Count];
            root.DropDownItems.CopyTo(old, 0);
            root.DropDownItems.Clear();
            foreach (ToolStripItem item in old) item.Dispose();
        }

        private void RebuildModelMenu()
        {
            ClearItems(modelMenu);
            List<ModelInfo> installed = ModelStore.Installed();

            if (installed.Count == 0)
            {
                var none = new ToolStripMenuItem("(нет установленных моделей)");
                none.Enabled = false;
                modelMenu.DropDownItems.Add(none);
                return;
            }

            foreach (ModelInfo model in installed)
            {
                ModelInfo chosen = model;
                var item = new ToolStripMenuItem(chosen.Id + "  (" + chosen.SizeText + ")");
                item.Checked = string.Equals(settings.ActiveModel, chosen.Id, StringComparison.OrdinalIgnoreCase);
                item.Click += (s, e) =>
                {
                    settings.ActiveModel = chosen.Id;
                    settings.Save();
                };
                modelMenu.DropDownItems.Add(item);
            }
        }

        private void RebuildMicMenu()
        {
            ClearItems(micMenu);

            var systemDefault = new ToolStripMenuItem("По умолчанию (системный)");
            systemDefault.Checked = settings.Microphone == null;
            systemDefault.Click += (s, e) =>
            {
                settings.Microphone = null;
                settings.Save();
            };
            micMenu.DropDownItems.Add(systemDefault);

            foreach (string name in Microphones.List())
            {
                string micName = name;
                var item = new ToolStripMenuItem(micName);
                item.Checked = string.Equals(settings.Microphone, micName, StringComparison.OrdinalIgnoreCase);
                item.Click += (s, e) =>
                {
                    settings.Microphone = micName;
                    settings.Save();
                };
                micMenu.DropDownItems.Add(item);
            }
        }

        private ToolStripMenuItem BuildModeMenu()
        {
            var root = new ToolStripMenuItem("Режим записи");

            AddModeItem(root, RecordMode.Hold, "Держу — говорю, отпустил — вставилось");
            AddModeItem(root, RecordMode.Toggle, "Нажал — запись, нажал ещё раз — стоп");

            UpdateModeMenu();
            return root;
        }

        private void AddModeItem(ToolStripMenuItem root, RecordMode mode, string title)
        {
            var item = new ToolStripMenuItem(title);
            item.Tag = mode;
            item.Click += (s, e) =>
            {
                settings.Mode = mode;
                settings.Save();
                UpdateModeMenu();
            };
            modeItems.Add(item);
            root.DropDownItems.Add(item);
        }

        private void UpdateModeMenu()
        {
            foreach (ToolStripMenuItem item in modeItems)
                item.Checked = (RecordMode)item.Tag == settings.Mode;
        }

        private ToolStripMenuItem BuildHotkeyMenu()
        {
            var root = new ToolStripMenuItem("Кнопка");

            foreach (HotkeySpec preset in HotkeySpec.Presets)
            {
                HotkeySpec spec = preset;
                var item = new ToolStripMenuItem(spec.ToString());
                item.Click += (s, e) => OnPresetHotkeyClicked(spec);
                hotkeyItems.Add(item);
                root.DropDownItems.Add(item);
            }

            var custom = new ToolStripMenuItem();
            custom.Click += (s, e) => OnCustomHotkeyClicked();
            hotkeyItems.Add(custom);   // последний элемент списка - «своя клавиша»
            root.DropDownItems.Add(custom);

            UpdateHotkeyMenu();
            return root;
        }

        private void UpdateHotkeyMenu()
        {
            bool isPreset = false;
            for (int i = 0; i < HotkeySpec.Presets.Length; i++)
            {
                bool selected = HotkeySpec.Presets[i].Equals(settings.Hotkey);
                hotkeyItems[i].Checked = selected;
                isPreset |= selected;
            }

            ToolStripMenuItem custom = hotkeyItems[hotkeyItems.Count - 1];
            custom.Checked = !isPreset;
            custom.Text = isPreset
                ? "своя клавиша или сочетание…"
                : "своя: " + settings.Hotkey + " (изменить…)";
        }

        private ToolStripMenuItem BuildLanguageMenu()
        {
            var root = new ToolStripMenuItem("Язык речи");
            var items = new List<ToolStripMenuItem>();

            foreach (LanguageOption option in AppSettings.Languages)
            {
                LanguageOption chosen = option;
                var item = new ToolStripMenuItem(chosen.Title);
                item.Checked = settings.Language == chosen.Code;
                item.Click += (s, e) =>
                {
                    settings.Language = chosen.Code;
                    settings.Save();
                    foreach (ToolStripMenuItem other in items)
                        other.Checked = ReferenceEquals(other, s);
                };
                items.Add(item);
                root.DropDownItems.Add(item);
            }
            return root;
        }

        // ---------- Установка моделей ----------

        private void OpenModelPicker(bool firstRun)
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
                Notify("Без модели диктовка не работает. Откройте меню значка → «Установить модель…».", true);
        }

        private async Task InstallAsync(ModelInfo model)
        {
            if (downloadWindow != null)
            {
                Notify("Скачивание уже идёт. Дождитесь его окончания или отмените.", true);
                downloadWindow.Activate();
                return;
            }

            var source = new CancellationTokenSource();
            var window = new DownloadWindow(model);
            downloadCancel = source;
            downloadWindow = window;
            window.CancelRequested += () => { try { source.Cancel(); } catch (ObjectDisposedException) { } };
            window.Show();

            try
            {
                await ModelDownloader.DownloadAsync(model, window.SetProgress, source.Token);

                ModelInfo active = ModelCatalog.Find(settings.ActiveModel);
                if (active == null || !ModelStore.IsInstalled(active))
                {
                    settings.ActiveModel = model.Id;
                    settings.Save();
                    Notify("Модель «" + model.Id + "» установлена и выбрана. " + HowToUse(), false);
                }
                else
                {
                    Notify("Модель «" + model.Id + "» установлена. Выбрать её можно в меню «Модель».", false);
                }
            }
            catch (OperationCanceledException)
            {
                Notify("Скачивание отменено. Начатое сохранено: при следующей попытке оно продолжится.", false);
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
                Notify("Не удалось скачать модель: " + ex.Message + " Проверьте интернет и повторите; " +
                       "скачанное ранее сохранено и не потеряется.", true);
            }
            finally
            {
                downloadWindow = null;
                downloadCancel = null;
                window.CloseNow();
                window.Dispose();
                source.Dispose();
            }
        }

        private void OpenFolder(string path)
        {
            try
            {
                Directory.CreateDirectory(path);
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
                Notify("Не удалось открыть папку: " + path, true);
            }
        }

        // ---------- Состояние, пауза, выход, уведомления ----------

        private string IdleTitle()
        {
            return AppInfo.Name + " " + AppInfo.Version + " — голос в текст";
        }

        private string HowToUse()
        {
            return settings.Mode == RecordMode.Hold
                ? "Держите " + settings.Hotkey + " и говорите, отпустите — текст вставится."
                : "Нажмите " + settings.Hotkey + ", говорите, нажмите ещё раз — текст вставится.";
        }

        private void OnStateChanged(DictationState state)
        {
            if (cleanedUp) return;
            switch (state)
            {
                case DictationState.Recording:
                    tray.Icon = iconRecording;
                    tray.Text = AppInfo.Name + " — идёт запись…";
                    break;
                case DictationState.Busy:
                    tray.Icon = iconBusy;
                    tray.Text = AppInfo.Name + " — распознаю…";
                    break;
                default:
                    tray.Icon = iconIdle;
                    tray.Text = paused ? AppInfo.Name + " — пауза" : IdleTitle();
                    break;
            }
        }

        private void TogglePause()
        {
            paused = !paused;
            pauseItem.Checked = paused;

            if (paused)
            {
                hotkeys.Unregister();
                workflow.Abort();
                tray.Text = AppInfo.Name + " — пауза";
                Notify("Пауза. Двойной клик по значку — продолжить.", false);
            }
            else
            {
                RegisterCurrentHotkey(false);
                tray.Text = IdleTitle();
                Notify("Работает. " + HowToUse(), false);
            }
        }

        private void ExitApplication()
        {
            CleanUp();
            ExitThread();
        }

        private void Notify(string text, bool warning)
        {
            if (cleanedUp) return;
            try
            {
                tray.ShowBalloonTip(5000, AppInfo.Name, text, warning ? ToolTipIcon.Warning : ToolTipIcon.Info);
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
            }
        }

        /// <summary>Освобождает всё, чем владеет программа. Безопасно вызывать повторно.</summary>
        private void CleanUp()
        {
            if (cleanedUp) return;
            cleanedUp = true;

            startupTimer.Stop();
            startupTimer.Dispose();

            CancellationTokenSource running = downloadCancel;
            if (running != null)
            {
                try { running.Cancel(); } catch (ObjectDisposedException) { }
            }

            workflow.Dispose();
            hotkeys.Dispose();
            tray.Visible = false;
            tray.Dispose();
            menu.Dispose();
            iconIdle.Dispose();
            iconRecording.Dispose();
            iconBusy.Dispose();
            settings.Save();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) CleanUp();
            base.Dispose(disposing);
        }
    }
}
