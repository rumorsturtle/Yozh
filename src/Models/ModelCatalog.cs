using System;

namespace Yozh.Models
{
    /// <summary>Все модели Whisper, которые умеет скачивать программа. Размеры приблизительные.</summary>
    internal static class ModelCatalog
    {
        public static readonly ModelInfo[] All =
        {
            new ModelInfo("tiny", "ggml-tiny.bin", 75, "самая быстрая и лёгкая, но русский распознаёт слабо"),
            new ModelInfo("base", "ggml-base.bin", 142, "быстрая, для русского точности маловато"),
            new ModelInfo("small", "ggml-small.bin", 466, "хороший баланс скорости и качества"),
            new ModelInfo("medium", "ggml-medium.bin", 1500, "точная, на процессоре заметно медленнее"),
            new ModelInfo("large-v3-turbo", "ggml-large-v3-turbo.bin", 1600, "почти как large-v3, но быстрее"),
            new ModelInfo("large-v3", "ggml-large-v3.bin", 3100, "самая точная и самая тяжёлая")
        };

        /// <summary>Какую модель предлагать первой, если пользователь не знает, что выбрать.</summary>
        public const string RecommendedId = "small";

        public static ModelInfo Find(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (ModelInfo model in All)
                if (string.Equals(model.Id, id, StringComparison.OrdinalIgnoreCase)) return model;
            return null;
        }
    }
}
