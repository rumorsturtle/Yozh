using System;
using System.Threading;
using System.Threading.Tasks;
using Yozh.Audio;
using Yozh.Core;
using Yozh.Interop;
using Yozh.Models;
using Yozh.Output;
using Yozh.Recognition;
using Timer = System.Windows.Forms.Timer;

namespace Yozh.Shell
{
    internal enum DictationState
    {
        Idle,
        Recording,
        Busy
    }

    /// <summary>
    /// Вся работа «голос - текст»: запись, распознавание, вставка.
    /// Всё выполняется в потоке окон, поэтому гонок между нажатиями нет.
    /// </summary>
    internal sealed class DictationWorkflow : IDisposable
    {
        private const double MinSeconds = 0.3;
        private const int QuietPeak = 300;

        private readonly AppSettings settings;
        private readonly Action<string, bool> notify;               // (текст, это предупреждение?)
        private readonly Action<DictationState> stateChanged;
        private readonly Recorder recorder = new Recorder();
        private readonly SpeechEngine engine;
        private readonly Timer releasePoll = new Timer();           // работает только пока идёт запись в режиме «держу»
        private readonly Timer limitTimer = new Timer();            // предел длины записи

        private DictationState state = DictationState.Idle;
        private CancellationTokenSource cancel;
        private int generation;

        public DictationWorkflow(AppSettings settings, Action<string, bool> notify, Action<DictationState> stateChanged)
        {
            this.settings = settings;
            this.notify = notify;
            this.stateChanged = stateChanged;
            engine = new SpeechEngine(settings.UseGpu);

            releasePoll.Interval = 30;
            releasePoll.Tick += (s, e) => OnReleasePoll();

            limitTimer.Interval = Recorder.MaxSeconds * 1000;
            limitTimer.Tick += (s, e) => OnLimit();
        }

        /// <summary>Нажата горячая клавиша.</summary>
        public void OnHotkey()
        {
            switch (state)
            {
                case DictationState.Idle:
                    Begin();
                    break;

                case DictationState.Recording:
                    // В режиме «держу» остановка идёт по отпусканию клавиши, повторное нажатие не нужно.
                    if (settings.Mode == RecordMode.Toggle) _ = FinishAsync();
                    break;

                case DictationState.Busy:
                    // Пользователь начал заново: прежняя работа прекращается.
                    CancelCurrent();
                    Begin();
                    break;
            }
        }

        /// <summary>Прекращает всё (пауза, выход).</summary>
        public void Abort()
        {
            CancelCurrent();
            releasePoll.Stop();
            limitTimer.Stop();
            recorder.Discard();
            SetState(DictationState.Idle);
        }

        private void Begin()
        {
            ModelInfo model = ModelCatalog.Find(settings.ActiveModel);
            if (model == null || !ModelStore.IsInstalled(model))
            {
                notify("Модель не выбрана или не установлена. Откройте меню значка → «Установить модель…».", true);
                return;
            }

            bool missing;
            int device = Microphones.Resolve(settings.Microphone, out missing);
            if (device == Microphones.NoDevice)
            {
                notify("Микрофон не найден. Подключите микрофон и попробуйте снова.", true);
                return;
            }
            if (missing)
                notify("Выбранный микрофон не найден, использую микрофон по умолчанию.", true);

            // Если предыдущая запись ещё закрывается (нажали заново во время распознавания), закрываем её сразу.
            if (recorder.IsRecording) recorder.Discard();

            try
            {
                recorder.Start(device);
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
                notify("Не удалось включить микрофон. Проверьте, что он подключён и что в «Параметры Windows → " +
                       "Конфиденциальность → Микрофон» разрешён доступ классическим приложениям.", true);
                return;
            }

            generation++;
            SetState(DictationState.Recording);
            limitTimer.Start();
            if (settings.Mode == RecordMode.Hold) releasePoll.Start();
        }

        private void OnReleasePoll()
        {
            if (Win32.IsKeyDown(settings.Hotkey.Vk)) return;
            releasePoll.Stop();
            _ = FinishAsync();
        }

        private void OnLimit()
        {
            limitTimer.Stop();
            notify("Достигнут предел записи (5 минут). Распознаю то, что записано.", false);
            _ = FinishAsync();
        }

        private async Task FinishAsync()
        {
            if (state != DictationState.Recording) return;

            releasePoll.Stop();
            limitTimer.Stop();
            SetState(DictationState.Busy);

            int myGeneration = generation;
            var source = new CancellationTokenSource();
            cancel = source;
            CancellationToken ct = source.Token;

            try
            {
                byte[] pcm = await recorder.StopAsync();
                ct.ThrowIfCancellationRequested();

                if (WavFormat.Seconds(pcm) < MinSeconds) return;   // случайное касание клавиши

                int peak = WavFormat.Peak(pcm);
                if (peak == 0)
                {
                    notify("Микрофон ничего не записал (полная тишина). Проверьте, что выбран нужный микрофон и что в " +
                           "«Параметры Windows → Конфиденциальность → Микрофон» разрешён доступ классическим приложениям.", true);
                    return;
                }
                if (peak < QuietPeak)
                {
                    notify("Голос почти не слышен. Говорите ближе к микрофону или выберите другой микрофон в меню.", true);
                    return;
                }

                ModelInfo model = ModelCatalog.Find(settings.ActiveModel);
                if (model == null || !ModelStore.IsInstalled(model))
                {
                    notify("Файл модели пропал. Установите модель заново через меню значка.", true);
                    return;
                }

                byte[] wav = WavFormat.Wrap(pcm);
                string raw = await engine.TranscribeAsync(wav, ModelStore.PathOf(model), settings.Language, ct);
                ct.ThrowIfCancellationRequested();

                string text = TextCleaner.Clean(raw);
                if (text.Length == 0)
                {
                    notify("Речь не распознана. Попробуйте сказать громче и чётче или выберите более точную модель.", false);
                    return;
                }

                bool pasted = await TextInserter.PasteAsync(text, ct);
                if (!pasted)
                    notify("Текст скопирован в буфер обмена, но вставить его не удалось. Нажмите Ctrl+V сами. " +
                           "(Если окно, куда нужна вставка, запущено от имени администратора, Ёж туда вставить не может.)", true);
            }
            catch (OperationCanceledException)
            {
                // Пользователь начал заново или поставил паузу: это не ошибка.
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
                notify(Explain(ex), true);
            }
            finally
            {
                if (cancel == source) cancel = null;
                source.Dispose();
                if (myGeneration == generation) SetState(DictationState.Idle);
            }
        }

        private void CancelCurrent()
        {
            CancellationTokenSource current = cancel;
            if (current != null) current.Cancel();
        }

        private void SetState(DictationState newState)
        {
            state = newState;
            stateChanged(newState);
        }

        /// <summary>Человеческое объяснение типичных сбоев.</summary>
        private static string Explain(Exception ex)
        {
            if (ex is DllNotFoundException || ex is BadImageFormatException || ex is EntryPointNotFoundException ||
                (ex.Message != null && ex.Message.IndexOf("native", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                return "Не удалось запустить движок распознавания. Установите «Распространяемый пакет Visual C++» " +
                       "(winget install Microsoft.VCRedist.2015+.x64). Если включено «Ускорение видеокартой», отключите его в меню " +
                       "и перезапустите Ёж. Подробности записаны в error.log.";
            }
            if (ex is OutOfMemoryException)
            {
                return "Не хватает оперативной памяти для этой модели. Выберите модель поменьше (меню «Модель»).";
            }
            return "Ошибка распознавания: " + ex.Message + " Если повторяется, возможно, файл модели повреждён: удалите его " +
                   "(меню «Открыть папку с моделями») и скачайте заново. Подробности в error.log.";
        }

        public void Dispose()
        {
            Abort();
            releasePoll.Dispose();
            limitTimer.Dispose();
            recorder.Dispose();
            engine.Dispose();
        }
    }
}
