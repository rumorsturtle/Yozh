using System;
using System.IO;
using System.Text;

namespace Yozh.Audio
{
    /// <summary>Мелкие операции со звуком: заголовок WAV и проверка громкости.</summary>
    internal static class WavFormat
    {
        /// <summary>Оборачивает сырой звук (16 кГц, 16 бит, моно) в WAV, который понимает Whisper.</summary>
        public static byte[] Wrap(byte[] pcm)
        {
            using (var stream = new MemoryStream(44 + pcm.Length))
            using (var writer = new BinaryWriter(stream, Encoding.ASCII, true))
            {
                writer.Write(Encoding.ASCII.GetBytes("RIFF"));
                writer.Write(36 + pcm.Length);
                writer.Write(Encoding.ASCII.GetBytes("WAVE"));
                writer.Write(Encoding.ASCII.GetBytes("fmt "));
                writer.Write(16);                          // размер блока fmt
                writer.Write((short)1);                    // PCM
                writer.Write((short)1);                    // моно
                writer.Write(Recorder.SampleRate);
                writer.Write(Recorder.BytesPerSecond);
                writer.Write((short)2);                    // байт на отсчёт
                writer.Write((short)16);                   // бит на отсчёт
                writer.Write(Encoding.ASCII.GetBytes("data"));
                writer.Write(pcm.Length);
                writer.Write(pcm);
                writer.Flush();
                return stream.ToArray();
            }
        }

        /// <summary>Самый громкий отсчёт в записи (0..32768). 0 - полная тишина.</summary>
        public static int Peak(byte[] pcm)
        {
            int peak = 0;
            for (int i = 0; i + 1 < pcm.Length; i += 2)
            {
                int sample = Math.Abs((int)BitConverter.ToInt16(pcm, i));
                if (sample > peak) peak = sample;
            }
            return peak;
        }

        public static double Seconds(byte[] pcm)
        {
            return (double)pcm.Length / Recorder.BytesPerSecond;
        }
    }
}
