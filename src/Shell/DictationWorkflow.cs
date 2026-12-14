using System;
using System.Threading;
using System.Threading.Tasks;
using Yozh.Audio;
using Yozh.Core;
using Yozh.Input;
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
    /// Вся работа «голос - текст»: запись, распознавание, вставка, повтор последней записи.
    /// Всё выполняется в потоке окон, поэтому гонок между нажатиями нет.
    /// </summary>
    internal sealed class DictationWorkflow : IDisposable
    {
        private const double MinSeconds = 0.3;      // короче - случайное касание клавиши
        private const int QuietPeak = 300;          // тише - голоса не слышно
        private const int DoublePressMs = 500;      // два нажатия быстрее этого - «повторить»

        private readonly AppSettings settings;
        private readonly Action<string, bool> notify;               // (текст, это предупреждение?)
        private readonly Action<DictationState> stateChanged;
        private readonly Recorder recorder = new Recorder();
        private readonly SpeechEngine engine;
        private readonly Timer releasePoll = new Timer();           // работает только пока идёт запись в режиме «держу»
        private readonly Timer limitTimer = new Timer();            // предел длины записи

        private DictationState state = DictationState.Idle;
        private CancellationTokenSource cancel;
        private int generation;             // номер «текущего дела»: устаревшие продолжения себя не показывают
        private long lastPressTick;
        private string recordLanguage = KeyboardLanguage.Auto;
        private Recording last;             // последняя удачная запись, хранится до появления новой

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

        // ---------- Нажатия ----------

        /// <summary>Нажата горячая клавиша.</summary>
        public void OnHotkey()
        {
            long now = Environment.TickCount64;
            bool isDouble = lastPressTick != 0 && now - lastPressTick <= DoublePressMs;
            lastPressTick = isDouble ? 0 : now;

            if (isDouble)
            {
                _ = RepeatAsync();
                return;
            }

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

        /// <summary>Прекращает всё (пауза, выход). Сохранённая запись остаётся.</summary>
        public void Abort()
        {
            StopEverything();
            SetState(DictationState.Idle);
        }

        /// <summary>Останавливает таймеры, отменяет работу и выбрасывает звук текущей записи.</summary>
        private void StopEverything()
        {
            generation++;
            CancelCurrent();
            releasePoll.Stop();
            limitTimer.Stop();
            recorder.Discard();
        }

        // ---------- Запись ----------

        private void Begin()
        {
            // Движок уже не смог запуститься из-за процессора или Windows: записывать голос бессмысленно.
            if (engine.LoadFailure is PlatformNotSupportedException)
            {
                notify(Explain(engine.LoadFailure), true);
                return;
            }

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

            // Язык берём в момент нажатия: по раскладке в окне, где стоит курсор.
            recordLanguage = KeyboardLanguage.Detect();

            // Пока человек говорит, загружаем модель в память: к концу фразы она обычно уже готова.
            _ = engine.WarmUpAsync(ModelStore.PathOf(model), recordLanguage);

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
            byte[] pcm;
            try
            {
                pcm = await recorder.StopAsync();
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
                notify("Сбой при остановке записи: " + ex.Message, true);
                if (myGeneration == generation) SetState(DictationState.Idle);
                return;
            }

            if (myGeneration != generation) return;   // за это время началось другое дело

            double seconds = WavFormat.Seconds(pcm);
            int peak = seconds < MinSeconds ? 0 : WavFormat.Peak(pcm);

            if (seconds < MinSeconds)
            {
                SetState(DictationState.Idle);   // случайное касание клавиши
                return;
            }
            if (peak == 0)
            {
                notify("Микрофон ничего не записал (полная тишина). Проверьте, что выбран нужный микрофон и что в " +
                       "«Параметры Windows → Конфиденциальность → Микрофон» разрешён доступ классическим приложениям.", true);
                SetState(DictationState.Idle);
                return;
            }
            if (peak < QuietPeak)
            {
                notify("Голос почти не слышен. Говорите ближе к микрофону или выберите другой микрофон в меню.", true);
                SetState(DictationState.Idle);
                return;
            }

            // Запись пригодна: она заменяет прежнюю сохранённую.
            var recording = new Recording(pcm, recordLanguage);
            last = recording;
            await RunAsync(recording, myGeneration);
        }

        // ---------- Повтор ----------

        /// <summary>Двойное нажатие: вставляет сохранённую запись ещё раз.</summary>
        private async Task RepeatAsync()
        {
            StopEverything();   // то, что успело начаться от первого нажатия, прекращаем

            Recording recording = last;
            if (recording == null)
            {
                SetState(DictationState.Idle);
                notify("Повторять пока нечего: сохранённой записи нет. Сначала надиктуйте фразу.", false);
                return;
            }

            await RunAsync(recording, generation);
        }

        // ---------- Распознавание и вставка ----------

        /// <summary>
        /// Доводит запись до текста (если ещё не распознана) и вставляет его.
        /// Для повтора с готовым текстом распознавание пропускается.
        /// </summary>
        private async Task RunAsync(Recording recording, int myGeneration)
        {
            var source = new CancellationTokenSource();
            cancel = source;
            CancellationToken ct = source.Token;
            SetState(DictationState.Busy);

            try
            {
                if (string.IsNullOrEmpty(recording.Text))
                {
                    ModelInfo model = ModelCatalog.Find(settings.ActiveModel);
                    if (model == null || !ModelStore.IsInstalled(model))
                    {
                        notify("Файл модели пропал. Установите модель заново через меню значка.", true);
                        return;
                    }

                    string modelPath = ModelStore.PathOf(model);
                    if (!engine.IsReady(modelPath))
                        notify("Загружаю модель в память… При первом разе это занимает время.", false);

                    byte[] wav = WavFormat.Wrap(recording.Pcm);
                    string raw = await engine.TranscribeAsync(wav, modelPath, recording.Language, ct);
                    ct.ThrowIfCancellationRequested();

                    recording.Text = TextCleaner.Clean(raw);
                }

                if (recording.Text.Length == 0)
                {
                    notify("Речь не распознана. Попробуйте сказать громче и чётче или выберите более точную модель.", false);
                    return;
                }

                PasteResult result = await TextInserter.PasteAsync(recording.Text, ct);
                if (result == PasteResult.CopiedOnly)
                    notify("Текст скопирован в буфер обмена, но вставить его не удалось. Нажмите Ctrl+V сами " +
                           "или нажмите клавишу записи дважды. (В окна, запущенные от имени администратора, Yozh вставить не может.)", true);
                else if (result == PasteResult.ClipboardBusy)
                    notify("Буфер обмена занят другой программой. Текст сохранён: нажмите клавишу записи дважды, чтобы вставить его ещё раз.", true);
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
            if (ex is PlatformNotSupportedException)
            {
                return "Движок распознавания не запустился на этом компьютере: процессор или версия Windows не " +
                       "поддерживаются. Попробуйте выключить «Ускорение видеокартой» и перезапустить Yozh. " +
                       "Подробности записаны в error.log: пришлите его автору.";
            }
            if (ex is DllNotFoundException || ex is BadImageFormatException || ex is EntryPointNotFoundException ||
                (ex.Message != null && ex.Message.IndexOf("native", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                return "Не удалось запустить движок распознавания. Установите «Распространяемый пакет Visual C++» " +
                       "(winget install Microsoft.VCRedist.2015+.x64). Если включено «Ускорение видеокартой», отключите его в меню " +
                       "и перезапустите Yozh. Подробности записаны в error.log.";
            }
            if (ex is OutOfMemoryException)
            {
                return "Не хватает оперативной памяти для этой модели. Выберите модель поменьше (меню «Модель»).";
            }
            return "Ошибка распознавания: " + ex.Message + " Запись сохранена: двойное нажатие клавиши повторит попытку. " +
                   "Если ошибка повторяется, возможно, файл модели повреждён: удалите его " +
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
