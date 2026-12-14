using System.Globalization;

namespace Yozh.Models
{
    /// <summary>Одна модель распознавания речи из каталога.</summary>
    internal sealed class ModelInfo
    {
        public readonly string Id;
        public readonly string FileName;
        public readonly int ApproxMb;
        public readonly string Description;

        public ModelInfo(string id, string fileName, int approxMb, string description)
        {
            Id = id;
            FileName = fileName;
            ApproxMb = approxMb;
            Description = description;
        }

        /// <summary>Откуда скачивается: официальное хранилище моделей whisper.cpp на Hugging Face.</summary>
        public string Url
        {
            get { return "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/" + FileName; }
        }

        /// <summary>Меньше этого файл считается неполным или испорченным.</summary>
        public long MinBytes
        {
            get { return (long)(ApproxMb * 1024L * 1024L * 0.8); }
        }

        public string SizeText
        {
            get { return ApproxMb >= 1000 ? "≈ " + (ApproxMb / 1000.0).ToString("0.0", CultureInfo.InvariantCulture).Replace('.', ',') + " ГБ" : "≈ " + ApproxMb + " МБ"; }
        }

        public override string ToString()
        {
            return Id + " (" + SizeText + ")";
        }
    }
}
