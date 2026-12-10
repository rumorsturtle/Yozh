using System;
using System.IO;
using System.Threading.Tasks;
using NAudio.Wave;
using Yozh.Core;

namespace Yozh.Audio
{
    /// <summary>
    /// Запись с микрофона: 16 кГц, 16 бит, моно (именно такой звук нужен распознаванию).
    /// Звук копится в памяти; размер ограничен MaxSeconds.
    /// </summary>
    internal sealed class Recorder : IDisposable
    {
        public const int SampleRate = 16000;
        public const int BytesPerSecond = SampleRate * 2;
        public const int MaxSeconds = 300;

        private const int MaxBytes = MaxSeconds * BytesPerSecond;

        private readonly object gate = new object();
        private WaveInEvent device;
        private MemoryStream buffer;
        private TaskCompletionSource<bool> stopSignal;

        public bool IsRecording { get; private set; }

        /// <summary>Включает запись. deviceNumber = Microphones.DefaultDevice - системный микрофон.</summary>
        public void Start(int deviceNumber)
        {
            if (IsRecording) return;

            buffer = new MemoryStream();
            stopSignal = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            WaveInEvent opened;
            if (deviceNumber == Microphones.DefaultDevice)
            {
                // Сначала «устройство по умолчанию» (-1), если драйвер его не принял - первое в списке.
                try
                {
                    opened = Open(-1);
                }
                catch (Exception ex)
                {
                    Logger.Error(ex);
                    opened = Open(0);
                }
            }
            else
            {
                opened = Open(deviceNumber);
            }

            device = opened;
            IsRecording = true;
        }

        private WaveInEvent Open(int number)
        {
            var created = new WaveInEvent();
            created.DeviceNumber = number;
            created.WaveFormat = new WaveFormat(SampleRate, 16, 1);
            created.BufferMilliseconds = 100;
            created.DataAvailable += OnData;
            created.RecordingStopped += OnStopped;

            try
            {
                created.StartRecording();
            }
            catch
            {
                created.DataAvailable -= OnData;
                created.RecordingStopped -= OnStopped;
                created.Dispose();
                throw;
            }
            return created;
        }

        private void OnData(object sender, WaveInEventArgs e)
        {
            lock (gate)
            {
                if (buffer == null) return;
                if (buffer.Length + e.BytesRecorded > MaxBytes) return;   // предел: лишнее отбрасываем
                buffer.Write(e.Buffer, 0, e.BytesRecorded);
            }
        }

        private void OnStopped(object sender, StoppedEventArgs e)
        {
            if (e.Exception != null) Logger.Error(e.Exception);
            TaskCompletionSource<bool> signal = stopSignal;
            if (signal != null) signal.TrySetResult(true);
        }

        /// <summary>Останавливает запись и возвращает звук (PCM 16 кГц, 16 бит, моно).</summary>
        public async Task<byte[]> StopAsync()
        {
            WaveInEvent current = device;
            if (current == null || !IsRecording) return new byte[0];

            Task stopped = stopSignal.Task;
            try
            {
                current.StopRecording();
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
            }

            // Ждём сигнал остановки, но не дольше 2 секунд, чтобы не зависнуть из-за драйвера.
            await Task.WhenAny(stopped, Task.Delay(2000));

            // Пока ждали, пользователь мог начать новую запись: чужой звук не трогаем.
            if (!ReferenceEquals(device, current)) return new byte[0];
            return TakeData();
        }

        /// <summary>Прекращает запись и выбрасывает звук (пауза, выход).</summary>
        public void Discard()
        {
            if (device == null) return;
            try
            {
                device.StopRecording();
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
            }
            TakeData();
        }

        private byte[] TakeData()
        {
            byte[] data;
            lock (gate)
            {
                data = buffer == null ? new byte[0] : buffer.ToArray();
                if (buffer != null) buffer.Dispose();
                buffer = null;
            }

            WaveInEvent old = device;
            device = null;
            IsRecording = false;
            if (old != null)
            {
                old.DataAvailable -= OnData;
                old.RecordingStopped -= OnStopped;
                old.Dispose();
            }
            return data;
        }

        public void Dispose()
        {
            Discard();
        }
    }
}
