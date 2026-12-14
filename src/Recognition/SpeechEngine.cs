using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Whisper.net;
using Whisper.net.LibraryLoader;
using Yozh.Core;
using Timer = System.Windows.Forms.Timer;

namespace Yozh.Recognition
{
    /// <summary>
    /// Распознавание речи (Whisper). Модель загружается при первой диктовке и выгружается
    /// из памяти, если ею не пользовались несколько минут.
    /// </summary>
    internal sealed class SpeechEngine : IDisposable
    {
        private const int IdleUnloadMinutes = 5;

        private readonly SemaphoreSlim gate = new SemaphoreSlim(1, 1);
        private readonly Timer idleTimer = new Timer();
        private WhisperFactory factory;
        private WhisperProcessor processor;
        private string loadedPath;
        private string loadedLanguage;
        private bool disposed;
        private string lastLoggedFailure;

        /// <summary>
        /// Почему не удалось загрузить движок или модель в последний раз (null - всё в порядке или ещё не пробовали).
        /// Нужно, чтобы не заставлять человека говорить в микрофон, когда распознавание заведомо не заработает.
        /// </summary>
        public Exception LoadFailure { get; private set; }

        public SpeechEngine(bool useGpu)
        {
            ConfigureRuntime(useGpu);

            // Одноразовый таймер выгрузки: заводится после каждой диктовки, не опрашивает ничего.
            idleTimer.Interval = IdleUnloadMinutes * 60 * 1000;
            idleTimer.Tick += (s, e) => UnloadIfIdle();
        }

        /// <summary>
        /// Выбор «движка»: видеокарта (Vulkan) с запасным процессором либо только процессор.
        /// Должен быть задан до первой загрузки модели, поэтому смена применяется после перезапуска.
        /// </summary>
        private static void ConfigureRuntime(bool useGpu)
        {
            try
            {
                // Библиотека сама пробует варианты по порядку и пропускает неподходящие:
                // обычный процессорный движок требует AVX, при его отсутствии берётся CpuNoAvx.
                if (useGpu)
                    RuntimeOptions.RuntimeLibraryOrder = [RuntimeLibrary.Vulkan, RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx];
                else
                    RuntimeOptions.RuntimeLibraryOrder = [RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx];
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
            }
        }

        /// <summary>Модель этого файла уже загружена в память и готова к работе.</summary>
        public bool IsReady(string modelPath)
        {
            return factory != null && processor != null &&
                   string.Equals(loadedPath, modelPath, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Загружает модель заранее, в фоне (вызывается в момент нажатия клавиши записи): пока человек
        /// говорит, модель успевает загрузиться, и текст появляется быстрее. Ошибки только пишутся в журнал.
        /// </summary>
        public async Task WarmUpAsync(string modelPath, string language)
        {
            if (disposed) return;
            await gate.WaitAsync();
            try
            {
                if (disposed) return;
                idleTimer.Stop();
                await Task.Run(() => Prepare(modelPath, language));
            }
            catch (Exception ex)
            {
                // Одну и ту же ошибку при каждом нажатии клавиши в журнал не пишем.
                string key = ex.GetType().Name + ": " + ex.Message;
                if (key != lastLoggedFailure)
                {
                    lastLoggedFailure = key;
                    Logger.Error(ex);
                }
            }
            finally
            {
                if (!disposed) idleTimer.Start();
                gate.Release();
            }
        }

        /// <summary>Превращает WAV (16 кГц, моно) в текст. Отмена через ct прекращает работу.</summary>
        public async Task<string> TranscribeAsync(byte[] wav, string modelPath, string language, CancellationToken ct)
        {
            await gate.WaitAsync(ct);
            try
            {
                idleTimer.Stop();

                // Загрузка модели - тяжёлая операция, выносим её из потока окон.
                WhisperProcessor ready = await Task.Run(() => Prepare(modelPath, language), ct);

                var text = new StringBuilder();
                using (var stream = new MemoryStream(wav, false))
                {
                    await foreach (var segment in ready.ProcessAsync(stream, ct))
                    {
                        text.Append(segment.Text).Append(' ');
                    }
                }
                return text.ToString();
            }
            finally
            {
                if (!disposed) idleTimer.Start();
                gate.Release();
            }
        }

        private WhisperProcessor Prepare(string modelPath, string language)
        {
            try
            {
                if (!string.Equals(loadedPath, modelPath, StringComparison.OrdinalIgnoreCase))
                {
                    Unload();
                    factory = WhisperFactory.FromPath(modelPath);
                    loadedPath = modelPath;
                }

                if (processor == null || !string.Equals(loadedLanguage, language, StringComparison.Ordinal))
                {
                    if (processor != null)
                    {
                        processor.Dispose();
                        processor = null;   // если сборка нового не удастся, старый (уже освобождённый) использовать нельзя
                        loadedLanguage = null;
                    }

                    // ВАЖНО: язык задаётся принудительно (по раскладке клавиатуры) и не заменяется автоопределением.
                    // На этом держится «перевод по раскладке»: русская раскладка и английская речь дают русский текст.
                    // Автоопределение ("auto") используется, только если раскладку определить нельзя.
                    processor = factory.CreateBuilder().WithLanguage(language).Build();
                    loadedLanguage = language;
                }

                LoadFailure = null;
                return processor;
            }
            catch (Exception ex)
            {
                LoadFailure = ex;
                throw;
            }
        }

        private void Unload()
        {
            if (processor != null) processor.Dispose();
            if (factory != null) factory.Dispose();
            processor = null;
            factory = null;
            loadedPath = null;
            loadedLanguage = null;
        }

        private void UnloadIfIdle()
        {
            idleTimer.Stop();
            if (!gate.Wait(0)) return;   // идёт распознавание - не трогаем
            try
            {
                Unload();
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
            }
            finally
            {
                gate.Release();
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            idleTimer.Stop();
            idleTimer.Dispose();

            // Если распознавание ещё идёт (его уже отменили, но оно закончится позже), модель не трогаем:
            // процесс всё равно завершается, а освобождение посреди работы могло бы вызвать сбой.
            // Ждать здесь нельзя: продолжение распознавания выполняется в этом же потоке окон, и выход завис бы.
            if (!gate.Wait(0)) return;
            try
            {
                Unload();
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
            }
            finally
            {
                gate.Release();
            }
        }
    }
}
