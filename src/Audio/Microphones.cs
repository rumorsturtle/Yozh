using System;
using System.Collections.Generic;
using NAudio.Wave;
using Yozh.Core;

namespace Yozh.Audio
{
    /// <summary>Список микрофонов Windows и выбор нужного по имени.</summary>
    internal static class Microphones
    {
        /// <summary>Микрофонов в системе нет.</summary>
        public const int NoDevice = -2;

        /// <summary>Системный микрофон по умолчанию.</summary>
        public const int DefaultDevice = -1;

        public static List<string> List()
        {
            var names = new List<string>();
            try
            {
                int count = WaveInEvent.DeviceCount;
                for (int i = 0; i < count; i++)
                    names.Add(WaveInEvent.GetCapabilities(i).ProductName);
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
            }
            return names;
        }

        /// <summary>
        /// Находит номер устройства по сохранённому имени. Если имени нет или такого микрофона
        /// больше нет, возвращает DefaultDevice и выставляет missing = true (когда имя было задано).
        /// </summary>
        public static int Resolve(string savedName, out bool missing)
        {
            missing = false;
            try
            {
                int count = WaveInEvent.DeviceCount;
                if (count <= 0) return NoDevice;
                if (string.IsNullOrEmpty(savedName)) return DefaultDevice;

                for (int i = 0; i < count; i++)
                {
                    if (string.Equals(WaveInEvent.GetCapabilities(i).ProductName, savedName, StringComparison.OrdinalIgnoreCase))
                        return i;
                }

                missing = true;
                return DefaultDevice;
            }
            catch (Exception ex)
            {
                Logger.Error(ex);
                return NoDevice;
            }
        }
    }
}
