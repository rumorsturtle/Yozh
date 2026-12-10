using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Yozh.Hotkeys;

namespace Yozh.Core
{
    /// <summary>Как работает клавиша записи.</summary>
    internal enum RecordMode
    {
        /// <summary>Держу клавишу - говорю, отпустил - текст вставился.</summary>
        Hold = 0,

        /// <summary>Нажал - запись, нажал ещё раз - стоп.</summary>
        Toggle = 1
    }

    /// <summary>Настройки пользователя: %APPDATA%\Yozh\settings.json.</summary>
    internal sealed class AppSettings
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions { WriteIndented = true };

        public HotkeySpec Hotkey { get; set; } = HotkeySpec.Presets[0];
        public RecordMode Mode { get; set; } = RecordMode.Hold;

        /// <summary>Имя микрофона; пусто - системный по умолчанию.</summary>
        public string Microphone { get; set; }

        /// <summary>Код выбранной модели (tiny, base, small...); пусто - ещё не выбрана.</summary>
        public string ActiveModel { get; set; }

        /// <summary>Пробовать считать на видеокарте. Применяется после перезапуска.</summary>
        public bool UseGpu { get; set; }

        public static AppSettings Load()
        {
            AppSettings settings = null;
            try
            {
                if (File.Exists(AppPaths.SettingsFile))
                {
                    string json = File.ReadAllText(AppPaths.SettingsFile, Encoding.UTF8);
                    settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex);   // испорченный файл не должен мешать запуску
            }

            if (settings == null) settings = new AppSettings();
            settings.Sanitize();
            return settings;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(AppPaths.DataDir);
                // Сначала пишем во временный файл, потом подменяем: сбой посреди записи не испортит настройки.
                string temp = AppPaths.SettingsFile + ".tmp";
                File.WriteAllText(temp, JsonSerializer.Serialize(this, JsonOptions), new UTF8Encoding(false));
                File.Move(temp, AppPaths.SettingsFile, true);
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
            }
        }

        /// <summary>Приводит значения к допустимым, если файл правили вручную.</summary>
        private void Sanitize()
        {
            if (Hotkey == null || !Hotkey.IsValid) Hotkey = HotkeySpec.Presets[0];
            if (Mode != RecordMode.Hold && Mode != RecordMode.Toggle) Mode = RecordMode.Hold;

            if (string.IsNullOrWhiteSpace(Microphone)) Microphone = null;
            if (string.IsNullOrWhiteSpace(ActiveModel)) ActiveModel = null;
        }
    }
}
